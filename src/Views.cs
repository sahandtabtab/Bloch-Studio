using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using V = System.Windows.Media.Media3D.Vector3D;

namespace Bloch
{
    // Retained visual children can be redrawn without invalidating layout on each tick.
    abstract class PlaybackView : FrameworkElement
    {
        protected readonly DrawingVisual Paper = new DrawingVisual();
        protected readonly DrawingVisual Foreground = new DrawingVisual();

        protected PlaybackView()
        {
            AddVisualChild(Paper);
            AddVisualChild(Foreground);
        }

        protected override int VisualChildrenCount { get { return 2; } }
        protected override Visual GetVisualChild(int index)
        {
            if (index == 0) return Paper;
            if (index == 1) return Foreground;
            throw new ArgumentOutOfRangeException("index");
        }

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
            DrawFrame();
        }

        public abstract void DrawFrame();
    }

    sealed class SphereView : PlaybackView
    {
        Figure figure;
        SpherePreview preview;
        public Figure Figure
        {
            get { return figure; }
            set { figure = value; preview = new SpherePreview(value); }
        }
        public Action<Camera> MoveCamera { get; set; }
        public Func<V,bool> Pick { get; set; }
        public Action BeginDrag { get; set; }
        Point anchor;
        Camera initial;

        public SphereView()
        {
            Cursor = Cursors.Hand;
            ToolTip = "Drag to orbit · Scroll to zoom · Double-click to reset";
            MouseLeftButtonDown += (s, e) => {
                if (Pick != null && Paper.Transform != null)
                {
                    V v;
                    Point point = Paper.Transform.Inverse.Transform(e.GetPosition(this));
                    if (new Projection(Figure.View,null,null).Pick(point,out v) && Pick(v)) return;
                }
                if (e.ClickCount == 2) { BeginDrag(); MoveCamera(Camera.Home); return; }
                anchor = e.GetPosition(this);
                initial = Figure.View;
                BeginDrag();
                CaptureMouse();
            };
            MouseMove += (s, e) => {
                if (!IsMouseCaptured) return;
                var delta = e.GetPosition(this) - anchor;
                MoveCamera(new Camera((initial.Yaw - delta.X * .009) % (2 * Math.PI),
                    Numbers.Clamp(initial.Pitch + delta.Y * .009, -Math.PI / 2, Math.PI / 2), initial.Zoom));
            };
            MouseLeftButtonUp += delegate { ReleaseMouseCapture(); };
            MouseWheel += (s, e) => {
                BeginDrag();
                var c = Figure.View;
                c.Zoom = Numbers.Clamp(c.Zoom * Math.Pow(1.1, e.Delta / 120.0), 1e-18, 8);
                MoveCamera(c);
            };
        }

        Size fitted;
        public override void DrawFrame()
        {
            double size = Math.Min(ActualWidth, ActualHeight);
            if (size < 1 || Figure == null) return;
            if (fitted != RenderSize)
            {
                fitted = RenderSize;
                double scale = size / Projection.Size;
                var transform = new MatrixTransform(scale, 0, 0, scale, (ActualWidth - size) / 2, (ActualHeight - size) / 2);
                transform.Freeze();
                Paper.Transform = Foreground.Transform = transform;
                var clip = new RectangleGeometry(new Rect(0, 0, Projection.Size, Projection.Size));
                clip.Freeze();
                Paper.Clip = Foreground.Clip = clip;
            }
            using (var dc = Foreground.RenderOpen()) preview.Draw(dc, Paper);
        }
    }

    // The editor replaces this cache on edits. Only time and camera change during playback.
    sealed class SpherePreview
    {
        readonly DrawingCache cache = new DrawingCache();
        readonly Figure scene;
        readonly Palette colors;
        readonly Dictionary<Layer, Dictionary<int, DrawingGroup>> paths =
            new Dictionary<Layer, Dictionary<int, DrawingGroup>>();
        readonly Dictionary<string, FormattedText> labels = new Dictionary<string, FormattedText>();
        Camera view;
        DrawingGroup background;

        public SpherePreview(Figure scene)
        {
            this.scene = scene;
            colors = new Palette(scene);
        }

        public void Draw(DrawingContext dc, DrawingVisual paper = null)
        {
            bool moved = background == null || view.Yaw != scene.View.Yaw ||
                view.Pitch != scene.View.Pitch || view.Zoom != scene.View.Zoom;
            if (moved)
            {
                view = scene.View;
                paths.Clear();
                var frame = new Artwork(Projection.Size, Projection.Size);
                new Projection(view, colors, frame).Background(scene, false);
                background = frame.Drawing(cache, labels);
                if (paper != null)
                    using (var layer = paper.RenderOpen()) layer.DrawDrawing(background);
            }
            if (paper == null) dc.DrawDrawing(background);
            foreach (var l in scene.Layers)
            {
                if (!l.Visible || l.Trail == Trail.None || scene.Frame.Nearby(l.Run)) continue;
                int start, last;
                var data = l.TrailPath(scene.Frame,scene.View.Zoom);
                Projection.Bounds(l, data, scene.Time, out start, out last);
                // Keep dashed paths continuous. Adjacent solid blocks share their boundary vertex.
                if (moved || l.Stroke == Stroke.Dashed)
                {
                    Part(l, start, last, scene.Time).Draw(dc, cache);
                    continue;
                }
                int overlap = l.Stroke == Stroke.Points ? 0 : 1;
                int end = last + 1 - overlap;
                // Reuse most of a short trail early, and bound the number of draws for dense data.
                int blockSize = data.Count < 4096 ? 256 : 512;
                while (start < end)
                {
                    int next = Math.Min(end, start + blockSize - start % blockSize);
                    if (next - start == blockSize || (start % blockSize == 0 && l.Trail == Trail.Entire))
                    {
                        Dictionary<int, DrawingGroup> blocks;
                        if (!paths.TryGetValue(l, out blocks)) paths[l] = blocks = new Dictionary<int, DrawingGroup>();
                        DrawingGroup block;
                        if (!blocks.TryGetValue(start, out block))
                            blocks[start] = block = Part(l, start, next - 1 + overlap, null).Drawing(cache);
                        dc.DrawDrawing(block);
                    }
                    else
                    {
                        Part(l, start, next - 1 + overlap, next == end ? (double?)scene.Time : null).Draw(dc, cache);
                        if (next == end) { start = last + 1; break; }
                    }
                    start = next;
                }
                if (start == last && l.Sampling == Sampling.Linear && l.Trail != Trail.Entire)
                    Part(l, start, last, scene.Time).Draw(dc, cache);
            }
            var live = new Artwork(Projection.Size, Projection.Size);
            var lens = new Projection(view, colors, live);
            lens.Markers(scene, false);
            if (scene.WavePlacement == 2) WavePicture.Draw(scene,live,colors,true);
            live.Draw(dc, cache);
        }

        Artwork Part(Layer layer, int first, int last, double? time)
        {
            var part = new Artwork(Projection.Size, Projection.Size);
            new Projection(view, colors, part).Trace(layer, scene.Frame, first, last, time);
            return part;
        }
    }

    sealed class PlotView : PlaybackView
    {
        public Figure Figure { get; set; }
        public Action<double> Scrub { get; set; }
        PlotLayout layout;
        readonly DrawingCache cache = new DrawingCache();

        public PlotView()
        {
            Cursor = Cursors.Cross;
            MouseLeftButtonDown += (s, e) => {
                if (layout == null) return;
                var point = e.GetPosition(this);
                foreach (double key in Figure.Keys.Keys)
                    if (key >= Figure.Start && key <= Figure.End && point.Y < 17 && Math.Abs(layout.X(key) - point.X) < 7)
                    {
                        Scrub(key);
                        return;
                    }
                CaptureMouse();
                Scrub(layout.Time(point.X));
            };
            MouseLeftButtonUp += delegate { ReleaseMouseCapture(); };
            MouseMove += (s, e) => {
                if (IsMouseCaptured && layout != null) Scrub(layout.Time(e.GetPosition(this).X));
            };
        }

        public void Refresh()
        {
            layout = null;
        }

        public override void DrawFrame()
        {
            if (ActualWidth < 160 || ActualHeight < 10 || Figure == null) return;
            if (layout == null || layout.Width != ActualWidth || layout.Height != ActualHeight)
            {
                layout = new PlotLayout(Figure, ActualWidth, ActualHeight);
                using (var dc = Paper.RenderOpen()) layout.Chart.Draw(dc, cache);
            }
            using (var dc = Foreground.RenderOpen()) layout.Cursor(Figure.Time, true).Draw(dc, cache);
        }
    }
}

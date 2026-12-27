using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Bloch
{
    sealed class SphereView : FrameworkElement
    {
        Figure figure;
        SpherePreview preview;
        public Figure Figure
        {
            get { return figure; }
            set { figure = value; preview = new SpherePreview(value); }
        }
        public Action<Camera> MoveCamera { get; set; }
        public Action BeginDrag { get; set; }
        Point anchor;
        Camera initial;

        public SphereView()
        {
            Cursor = Cursors.Hand;
            ToolTip = "Drag to orbit · Scroll to zoom · Double-click to reset";
            MouseLeftButtonDown += (s, e) => {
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

        protected override void OnRender(DrawingContext dc)
        {
            var rect = new Rect(RenderSize);
            dc.DrawRectangle(Brushes.Transparent, null, rect);
            double size = Math.Min(ActualWidth, ActualHeight);
            if (size < 1 || Figure == null) return;
            double scale = size / Projection.Size;
            dc.PushTransform(new TranslateTransform((ActualWidth - size) / 2, (ActualHeight - size) / 2));
            dc.PushTransform(new ScaleTransform(scale, scale));
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, Projection.Size, Projection.Size)));
            preview.Draw(dc);
            dc.Pop();
            dc.Pop();
            dc.Pop();
        }
    }

    // The editor replaces this cache on edits. Only time and camera change during playback.
    sealed class SpherePreview
    {
        const int BlockSize = 512;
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
            colors = new Palette(scene.Dark);
        }

        public void Draw(DrawingContext dc)
        {
            bool moved = background == null || view.Yaw != scene.View.Yaw ||
                view.Pitch != scene.View.Pitch || view.Zoom != scene.View.Zoom;
            if (moved)
            {
                view = scene.View;
                paths.Clear();
                background = Projection.Background(scene, colors, false).Drawing(labels);
            }
            dc.DrawDrawing(background);
            foreach (var l in scene.Layers)
            {
                if (!l.Visible || l.Trail == Trail.None) continue;
                int start, last;
                Projection.Bounds(l, scene.Time, out start, out last);
                // Keep dashed paths continuous. Adjacent solid blocks share their boundary vertex.
                if (moved || l.Stroke == Stroke.Dashed)
                {
                    Part(l, start, last, scene.Time).Draw(dc);
                    continue;
                }
                int overlap = l.Stroke == Stroke.Points ? 0 : 1;
                int end = last + 1 - overlap;
                while (start < end)
                {
                    int next = Math.Min(end, start + BlockSize - start % BlockSize);
                    if (next - start == BlockSize || (start % BlockSize == 0 && l.Trail == Trail.Entire))
                    {
                        Dictionary<int, DrawingGroup> blocks;
                        if (!paths.TryGetValue(l, out blocks)) paths[l] = blocks = new Dictionary<int, DrawingGroup>();
                        DrawingGroup block;
                        if (!blocks.TryGetValue(start, out block))
                            blocks[start] = block = Part(l, start, next - 1 + overlap, null).Drawing();
                        dc.DrawDrawing(block);
                    }
                    else
                    {
                        Part(l, start, next - 1 + overlap, next == end ? (double?)scene.Time : null).Draw(dc);
                        if (next == end) { start = last + 1; break; }
                    }
                    start = next;
                }
                if (start == last && l.Sampling == Sampling.Linear && l.Trail != Trail.Entire)
                    Part(l, start, last, scene.Time).Draw(dc);
            }
            var live = new Artwork(Projection.Size, Projection.Size);
            var lens = new Projection(view, colors, live);
            foreach (var l in scene.Layers) if (l.Visible) lens.Marker(l, scene.Time, scene.Projection);
            live.Draw(dc);
        }

        Artwork Part(Layer layer, int first, int last, double? time)
        {
            var part = new Artwork(Projection.Size, Projection.Size);
            new Projection(view, colors, part).Trace(layer, first, last, time);
            return part;
        }
    }

    sealed class PlotView : FrameworkElement
    {
        public Figure Figure { get; set; }
        public Action<double> Scrub { get; set; }
        PlotLayout layout;
        DrawingGroup chart;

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
            chart = null;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (ActualWidth < 160 || ActualHeight < 10 || Figure == null) return;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
            if (layout == null || layout.Width != ActualWidth || layout.Height != ActualHeight)
            {
                layout = new PlotLayout(Figure, ActualWidth, ActualHeight);
                chart = layout.Chart.Drawing();
            }
            dc.DrawDrawing(chart);
            layout.Cursor(Figure.Time, true).Draw(dc);
        }
    }
}

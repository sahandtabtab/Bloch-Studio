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
        const double Left = 44, Right = 27, Top = 8, Bottom = 26;
        double span, mid, extent, low, high, start, duration;
        readonly List<Layer> visible = new List<Layer>();
        DrawingGroup chart;
        Size chartSize;
        Palette colors;

        public PlotView()
        {
            Cursor = Cursors.Cross;
            MouseLeftButtonDown += (s, e) => {
                var point = e.GetPosition(this);
                foreach (double key in Figure.Keys.Keys)
                    if (point.Y < Top + 10 && Math.Abs(X(key) - point.X) < 7) { Scrub(key); return; }
                CaptureMouse();
                Seek(point.X);
            };
            MouseLeftButtonUp += delegate { ReleaseMouseCapture(); };
            MouseMove += (s, e) => { if (IsMouseCaptured) Seek(e.GetPosition(this).X); };
        }

        void Seek(double x)
        {
            if (span > 0) Scrub(Figure.Start + Numbers.Clamp((x - Left) / span, 0, 1) * Figure.Duration);
        }

        public void Refresh()
        {
            chart = null;
            InvalidateVisual();
        }

        double X(double time) { return Left + span * (duration == 0 ? 0 : (time - start) / duration); }
        double Y(double value) { return mid - extent * ((value - low) / (high - low) - .5); }
        bool Compare { get { return Figure.Channel >= Channel.Separation; } }
        double Value(Layer layer, double time)
        {
            return Figure.Measure(Figure.Channel, layer.Value(time), Compare ? visible[1].Value(time) : new System.Windows.Media.Media3D.Vector3D());
        }

        static string Tick(double x)
        {
            return x.ToString("G3", Numbers.Invariant);
        }

        void Build()
        {
            visible.Clear();
            visible.AddRange(Figure.Layers.Where(l => l.Visible));
            colors = new Palette(Figure.Dark);
            span = ActualWidth - Left - Right;
            start = Figure.Start;
            duration = Figure.Duration;
            extent = ActualHeight - Top - Bottom;
            mid = Top + extent / 2;
            var art = new Artwork(ActualWidth, ActualHeight);
            chartSize = RenderSize;
            chart = new DrawingGroup();
            high = Math.Max(1, visible.Select(l => l.Data.Peak).DefaultIfEmpty(1).Max());
            if (Figure.Channel == Channel.Angle) high = 180;
            if (Figure.Channel == Channel.Separation) high *= 2;
            low = Figure.Channel < Channel.Length ? -high : 0;

            int steps = span > 420 ? 5 : 3;
            for (int i = 0; i <= steps; i++)
            {
                double fraction = (double)i / steps;
                double x = Left + fraction * span;
                art.Line(new Point(x, Top), new Point(x, Top + extent), colors.Rule, .7);
                if (Figure.Duration > 0 || i == 0)
                    art.Text(new Point(x, ActualHeight - 10), Tick(Figure.Start + Figure.Duration * fraction) + " s", 13, colors.Muted);
            }
            for (int i = 0; i <= 2; ++i)
            {
                double v = low + (high - low) * i / 2;
                var y = Y(v);
                art.Line(new Point(Left, y), new Point(Left + span, y), i == 1 ? colors.Tone(colors.Muted, .58) : colors.Rule, .85);
                art.Text(new Point(20, y), Tick(v) + (Figure.Channel == Channel.Angle ? "°" : ""), 13, colors.Muted);
            }

            if (Compare && visible.Count < 2)
                art.Text(new Point(Left + span / 2, mid - 12), "Show two trajectories to compare", 15, colors.Muted);
            else if (Compare)
            {
                var points = new List<Point>();
                // Include every supplied timestamp, even when a short interval falls between pixels.
                int count = Math.Max(1, (int)Math.Ceiling(span * 2));
                var times = new SortedSet<double>();
                for (int i = 0; i <= count; ++i)
                    times.Add(start + duration * ((double)i / count));
                foreach (var layer in visible.Take(2))
                    for (int i = 0; i < layer.Data.Count; ++i)
                        times.Add(layer.Data.Time(i) + layer.Offset);
                foreach (double time in times)
                {
                    double v = Value(visible[0], time);
                    if (double.IsNaN(v)) { art.Path(points, colors.Accent, 1.8); points.Clear(); }
                    else points.Add(new Point(X(time), Y(v)));
                }
                art.Path(points, colors.Accent, 1.8);
            }
            else foreach (var layer in visible)
            {
                var data = layer.Data;
                string color = colors.Colors[layer.Color];
                var points = new List<Point>();
                for (int i = 0; i < data.Count; ++i)
                {
                    var v = Figure.Measure(Figure.Channel, data.At(i), new System.Windows.Media.Media3D.Vector3D());
                    var point = new Point(X(data.Time(i) + layer.Offset), Y(v));
                    if (layer.Stroke == Stroke.Points || data.Count == 1) art.Circle(point, 2.7, color);
                    else
                    {
                        if (i > 0 && layer.Sampling == Sampling.Hold) points.Add(new Point(point.X, points.Last().Y));
                        if (i > 0 && layer.Sampling == Sampling.Linear && Figure.Channel == Channel.Length)
                        {
                            int stepsPerInterval = Math.Min(128, (int)((point.X - points.Last().X) / 2));
                            for (int step = 1; step < stepsPerInterval; step++)
                            {
                                double t = data.Time(i - 1) + (data.Time(i) - data.Time(i - 1)) * step / stepsPerInterval;
                                points.Add(new Point(X(t + layer.Offset), Y(data.Sample(t, Sampling.Linear).Length)));
                            }
                        }
                        points.Add(point);
                    }
                }
                art.Path(points, color, 1.8, layer.Stroke == Stroke.Dashed);
            }

            using (var dc = chart.Open()) art.Draw(dc);
            chart.Freeze();
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (ActualWidth <= Left + Right || ActualHeight <= Top + Bottom || Figure == null) return;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
            if (chart == null || chartSize != RenderSize) Build();
            dc.DrawDrawing(chart);
            double t = Figure.Time;
            var overlay = new Artwork(ActualWidth, ActualHeight);
            overlay.Line(new Point(X(t), Top - 4), new Point(X(t), Top + extent + 4), colors.Ink, 1.25);
            overlay.Circle(new Point(X(t), Top - 4), 3.5, colors.Ink);
            foreach (double key in Figure.Keys.Keys)
            {
                if (key < Figure.Start || key > Figure.End) continue;
                double x = X(key);
                overlay.Path(new[] { new Point(x, 1), new Point(x + 6, 7), new Point(x, 13), new Point(x - 6, 7) },
                    colors.Panel, 1, false, key == t ? colors.Accent : colors.Colors[1]);
            }
            if (!Compare || visible.Count >= 2)
                foreach (var layer in visible)
                {
                    double v = Value(layer, t);
                    if (!double.IsNaN(v))
                    {
                        double x = X(Compare ? t : Numbers.Clamp(t, layer.Start, layer.End));
                        if (!Compare && layer.Stroke == Stroke.Points && layer.Sampling == Sampling.Hold)
                            x = X(layer.Data.Time(layer.Data.Index(layer.Local(t))) + layer.Offset);
                        overlay.Circle(new Point(x, Y(v)), 4, colors.Panel, Compare ? colors.Accent : colors.Colors[layer.Color], 2);
                    }
                    if (Compare) break;
                }
            overlay.Draw(dc);
        }
    }
}

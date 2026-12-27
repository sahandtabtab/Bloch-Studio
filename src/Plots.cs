using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using V = System.Windows.Media.Media3D.Vector3D;

namespace Bloch
{
    // All rows use the same scientific time grid, even when the layers have different clocks.
    // The chart is static while playing. Only the shared playhead and markers change.
    sealed class PlotLayout
    {
        sealed class Row
        {
            public Channel Channel;
            public double Top, Bottom, Low, High;
            public double Y(double v) { return Bottom - (Bottom - Top) * ((v - Low) / (High - Low)); }
            public bool Comparison { get { return Channel >= Channel.Separation; } }
        }

        public readonly double Width, Height;
        public readonly Artwork Chart;
        readonly Figure scene;
        readonly Palette ink;
        readonly Layer[] visible;
        readonly List<Row> rows = new List<Row>();
        readonly double start, duration, left, span;
        readonly bool exporting;
        SortedSet<double> times;

        public static string Title(Channel channel)
        {
            switch (channel)
            {
                case Channel.Length: return "Magnitude";
                case Channel.Separation: return "Vector separation";
                case Channel.Angle: return "Angular deviation";
                default: return channel + " component";
            }
        }

        public double X(double t) { return left + span * (duration == 0 ? 0 : (t - start) / duration); }

        public double Time(double x)
        {
            if (x <= left) return start;
            if (x >= left + span) return scene.End;
            return start + (x - left) / span * duration;
        }

        public PlotLayout(Figure scene, double width, double height, bool exporting = false, bool transparent = false)
        {
            this.scene = scene;
            this.exporting = exporting;
            Width = width;
            Height = height;
            start = scene.Start;
            duration = scene.Duration;
            visible = scene.Layers.Where(l => l.Visible).ToArray();
            ink = new Palette(scene.Dark);
            Chart = new Artwork(width, height);
            if (scene.Plots.Count == 0)
            {
                left = 8;
                span = Width - 2 * left;
                Chart.Line(new Point(left, Height / 2), new Point(left + span, Height / 2), ink.Rule, 3);
                return;
            }

            if (exporting && !transparent)
                Chart.Path(new[] { new Point(), new Point(width, 0), new Point(width, height), new Point(0, height) },
                    null, 0, false, ink.Paper);
            double peak = Math.Max(1, visible.Select(l => l.Data.Peak).DefaultIfEmpty(1).Max());
            left = (exporting ? 96 : 76) + (peak >= 500 ? 25 : 0);
            span = Width - left - (exporting ? 40 : 32);
            double band = (height - (exporting ? 37 : 20)) / scene.Plots.Count;
            double gap = Math.Min(band * .20, exporting ? 14 : 10);
            int divisions = span > 420 ? 5 : 3;
            if (Math.Max(Math.Abs(start), Math.Abs(scene.End)) >= 1e4) divisions = Math.Max(1, (int)(span / 110));
            for (int i = 0; i < scene.Plots.Count; i++)
            {
                var c = scene.Plots[i];
                double high = c == Channel.Angle ? 180 : c == Channel.Separation ? peak * 2 : peak;
                var row = new Row { Channel = c, Top = i * band + gap, Bottom = (i + 1) * band - gap,
                    Low = c < Channel.Length ? -high : 0, High = high };
                rows.Add(row);
                Axes(row, divisions);
                if (row.Comparison)
                {
                    if (visible.Length >= 2) Comparison(row);
                    else if (!exporting) Chart.Text(new Point(left + span / 2, row.Y(high / 2)),
                        "Show two trajectories to compare", 14, ink.Muted);
                }
                else foreach (var l in visible) Trace(row, l);
            }
            for (int i = 0; i <= divisions; i++)
            {
                if (duration == 0 && i != 0) break;
                double u = (double)i / divisions;
                Chart.Text(new Point(left + u * span, height - (exporting ? 27 : 10)),
                    Numbers.Short(start + duration * u) + " s", exporting ? 15 : 13, ink.Muted);
            }
        }

        void Axes(Row row, int divisions)
        {
            double x = exporting ? 32 : 19, y = (row.Top + row.Bottom) * .5;
            double font = exporting ? 19 : 16;
            if (row.Channel < Channel.Length)
            {
                Chart.Text(new Point(x - 3, y), "M", font, ink.Ink, true);
                Chart.Text(new Point(x + 8, y + 4), row.Channel.ToString().ToLowerInvariant(), font * .77, ink.Ink, true);
            }
            else
            {
                var text = row.Channel == Channel.Length ? "|M|" : row.Channel == Channel.Angle ? "θ" : "|ΔM|";
                Chart.Text(new Point(x, y), text, font, ink.Ink, true);
            }
            for (int i = 0; i <= divisions; i++)
            {
                double tick = left + span * i / divisions;
                Chart.Line(new Point(tick, row.Top), new Point(tick, row.Bottom), ink.Rule, .8);
            }
            for (int i = 0; i < 3; i++)
            {
                double v = row.Low + (row.High - row.Low) * i / 2;
                double pos = row.Y(v);
                Chart.Line(new Point(left, pos), new Point(left + span, pos),
                    i == 1 ? ink.Tone(ink.Muted, .5) : ink.Rule, .9);
                if (i == 1 && row.Bottom - row.Top < 39) continue;
                Chart.Text(new Point((x + 18 + left) / 2, pos), v.ToString("G3", Numbers.Invariant) +
                    (row.Channel == Channel.Angle ? "°" : ""), exporting ? 14 : 12, ink.Muted);
            }
        }

        void Trace(Row row, Layer layer)
        {
            var data = layer.Data;
            string color = ink.Colors[layer.Color];
            var points = new List<Point>();
            for (int i = 0; i < data.Count; ++i)
            {
                double v = Figure.Measure(row.Channel, data.At(i), new V());
                var point = new Point(X(data.Time(i) + layer.Offset), row.Y(v));
                if (layer.Stroke == Stroke.Points || data.Count == 1) Chart.Circle(point, 2.7, color);
                else
                {
                    if (i > 0 && layer.Sampling == Sampling.Hold) points.Add(new Point(point.X, points.Last().Y));
                    if (i > 0 && layer.Sampling == Sampling.Linear && row.Channel == Channel.Length)
                    {
                        int steps = Math.Min(128, (int)((point.X - points.Last().X) / 2));
                        for (int step = 1; step < steps; step++)
                        {
                            double t = data.Time(i - 1) + (data.Time(i) - data.Time(i - 1)) * step / steps;
                            points.Add(new Point(X(t + layer.Offset), row.Y(data.Sample(t, Sampling.Linear).Length)));
                        }
                    }
                    points.Add(point);
                }
            }
            Chart.Path(points, color, 1.8, layer.Stroke == Stroke.Dashed);
        }

        void Comparison(Row row)
        {
            if (times == null)
            {
                times = new SortedSet<double>();
                int steps = (int)Math.Ceiling(span * 2);
                for (int i = 0; i <= steps; i++) times.Add(start + duration * ((double)i / steps));
                foreach (var layer in visible.Take(2))
                    for (int i = 0; i < layer.Data.Count; ++i) times.Add(layer.Data.Time(i) + layer.Offset);
            }
            var points = new List<Point>();
            foreach (double time in times)
            {
                double v = Figure.Measure(row.Channel, visible[0].Value(time), visible[1].Value(time));
                if (double.IsNaN(v)) { Chart.Path(points, ink.Accent, 1.8); points.Clear(); }
                else points.Add(new Point(X(time), row.Y(v)));
            }
            Chart.Path(points, ink.Accent, 1.8);
        }

        public Artwork Cursor(double time, bool showKeys)
        {
            var art = new Artwork(Width, Height);
            double x = X(time);
            if (rows.Count == 0)
            {
                art.Line(new Point(left, Height / 2), new Point(x, Height / 2), ink.Accent, 3);
                art.Circle(new Point(x, Height / 2), 5, ink.Accent, ink.Panel, 1);
            }
            else
            {
                double y = rows.First().Top - 3;
                art.Line(new Point(x, y), new Point(x, rows.Last().Bottom + 3), ink.Ink, 1.2);
                art.Circle(new Point(x, y), 3, ink.Ink);
                foreach (var row in rows)
                {
                    if (row.Comparison && visible.Length < 2) continue;
                    foreach (var layer in visible)
                    {
                        double v = Figure.Measure(row.Channel, layer.Value(time), row.Comparison ? visible[1].Value(time) : new V());
                        if (!double.IsNaN(v))
                        {
                            double t = row.Comparison ? time : Numbers.Clamp(time, layer.Start, layer.End);
                            if (!row.Comparison && layer.Stroke == Stroke.Points && layer.Sampling == Sampling.Hold)
                                t = layer.Data.Time(layer.Data.Index(layer.Local(time))) + layer.Offset;
                            art.Circle(new Point(X(t), row.Y(v)), 3.7, exporting ? ink.Paper : ink.Panel,
                                row.Comparison ? ink.Accent : ink.Colors[layer.Color], 2);
                        }
                        if (row.Comparison) break;
                    }
                }
            }
            if (showKeys) foreach (double key in scene.Keys.Keys)
            {
                if (key < start || key > scene.End) continue;
                double k = X(key), y = rows.Count == 0 ? Height / 2 : 7;
                art.Path(new[] { new Point(k, y - 6), new Point(k + 6, y), new Point(k, y + 6), new Point(k - 6, y) },
                    ink.Panel, 1, false, key == time ? ink.Accent : ink.Colors[1]);
            }
            return art;
        }
    }
}

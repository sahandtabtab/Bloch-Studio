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
            public bool Comparison { get { return Channel.IsComparison(); } }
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
        readonly Dictionary<Layer, Track> fields = new Dictionary<Layer, Track>();

        public static string Title(Channel channel, bool lab = false)
        {
            if (lab && channel.IsField()) return "XYZ"[(int)channel - (int)Channel.Bx] + " lab field · rad/s";
            switch (channel)
            {
                case Channel.XYZ: return "XYZ · Combined";
                case Channel.Length: return "Magnitude";
                case Channel.Theta: return "θ · Polar angle";
                case Channel.Phi: return "φ · Azimuth";
                case Channel.Separation: return "Vector separation";
                case Channel.Angle: return "Angular deviation";
                case Channel.RwaAngle: return "RWA · Angular deviation";
                case Channel.Bx: return "X control · rad/s";
                case Channel.By: return "Y control · rad/s";
                case Channel.Bz: return "Z control · rad/s";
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
            ink = new Palette(scene);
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
            left = (exporting ? 96 : 76) + (scene.Plots.Any(c => c.IsField() || c == Channel.RwaAngle) ? 45 : peak >= 500 ? 25 : 0);
            span = Width - left - (exporting ? 40 : 32);
            double band = (height - (exporting ? 37 : 20)) / scene.Plots.Count;
            double gap = Math.Min(band * .20, exporting ? 14 : 10);
            int divisions = span > 420 ? 5 : 3;
            if (Math.Max(Math.Abs(start), Math.Abs(scene.End)) >= 1e4) divisions = Math.Max(1, (int)(span / 110));
            for (int i = 0; i < scene.Plots.Count; i++)
            {
                var c = scene.Plots[i];
                double high = c == Channel.Phi ? 360 : c == Channel.Theta || c == Channel.Angle ? 180 :
                    c == Channel.Separation ? peak * 2 : peak;
                if (c.IsField()) high = FieldPeak(c);
                if (c == Channel.RwaAngle) high = RwaPeak();
                var row = new Row { Channel = c, Top = i * band + gap, Bottom = (i + 1) * band - gap,
                    Low = c < Channel.Length || c == Channel.XYZ || c.IsField() ? -high : 0, High = high };
                rows.Add(row);
                Axes(row, divisions);
                if (c == Channel.XYZ)
                {
                    foreach (var layer in visible)
                        for (int k = 0; k < 3; k++) Trace(row,layer,k);
                }
                else if (c.IsField())
                {
                    foreach (var l in visible) if (l.Run != null) FieldTrace(row, l);
                }
                else if (c == Channel.RwaAngle)
                {
                    foreach (var l in visible) if (errors.ContainsKey(l)) RwaTrace(row,l);
                    if (!exporting && errors.Count == 0)
                        Chart.Text(new Point(left+span/2,row.Y(high/2)),"Show a linear drive to compare",14,ink.Muted);
                }
                else if (row.Comparison)
                {
                    if (visible.Length >= 2) Comparison(row);
                    else if (!exporting) Chart.Text(new Point(left + span / 2, row.Y(high / 2)),
                        "Show two trajectories to compare", 14, ink.Muted);
                }
                else foreach (var l in visible) Trace(row, l);
            }
            bool shortTime = visible.Any(l => l.Run != null) && duration < .1;
            double scale = shortTime ? (duration < .0001 ? 1e6 : 1e3) : 1;
            for (int i = 0; i <= divisions; i++)
            {
                if (duration == 0 && i != 0) break;
                double u = (double)i / divisions;
                Chart.Text(new Point(left + u * span, height - (exporting ? 27 : 10)),
                    Numbers.Short((start + duration * u) * scale) + (scale == 1 ? " s" : scale == 1e3 ? " ms" : " µs"),
                    exporting ? 15 : 13, ink.Muted);
            }
        }

        void Axes(Row row, int divisions)
        {
            double x = exporting ? 32 : 19, y = (row.Top + row.Bottom) * .5;
            double font = exporting ? 19 : 16;
            if (row.Channel.IsField())
            {
                double dy = exporting ? 10 : 8;
                Chart.Text(new Point(x - 3, y - dy), "b", font, ink.Ink, true);
                Chart.Text(new Point(x + 6, y - dy + 4), row.Channel.ToString().Substring(1), font * .77, ink.Ink, true);
                Chart.Text(new Point(x, y + dy), "rad/s", exporting ? 12 : 10, ink.Muted);
            }
            else if (row.Channel == Channel.RwaAngle)
            {
                Chart.Text(new Point(x,y-7),"α",font,ink.Polar,true);
                Chart.Text(new Point(x,y+8),"RWA",exporting ? 13 : 11,ink.Polar);
            }
            else if (row.Channel == Channel.XYZ)
            {
                for (int k = 0; k < 3; k++)
                    Chart.Text(new Point(x+(k-1)*11,y),"xyz"[k].ToString(),font,ink.Colors[k],true);
            }
            else if (row.Channel < Channel.Length)
            {
                Chart.Text(new Point(x - 3, y), "M", font, ink.Ink, true);
                Chart.Text(new Point(x + 8, y + 4), row.Channel.ToString().ToLowerInvariant(), font * .77, ink.Ink, true);
            }
            else if (row.Channel.IsDirection())
            {
                bool polar = row.Channel == Channel.Theta;
                Chart.Text(new Point(x, y), polar ? "θ" : "φ", font + 2, polar ? ink.Polar : ink.Azimuth, true);
            }
            else
            {
                var text = row.Channel == Channel.Length ? "|M|" : row.Channel == Channel.Angle ? "α" : "|ΔM|";
                Chart.Text(new Point(x, y), text, font, ink.Ink, true);
            }
            for (int i = 0; !ink.Minimal && i <= divisions; i++)
            {
                double tick = left + span * i / divisions;
                Chart.Line(new Point(tick, row.Top), new Point(tick, row.Bottom), ink.Rule, .8);
            }
            for (int i = 0; i < 3; i++)
            {
                double v = row.Low + (row.High - row.Low) * i / 2;
                double pos = row.Y(v);
                if (!ink.Minimal || v == 0)
                    Chart.Line(new Point(left, pos), new Point(left + span, pos),
                        !ink.Minimal && i == 1 ? ink.Tone(ink.Muted, .5) : ink.Rule, .9);
                if (i == 1 && row.Bottom - row.Top < 39) continue;
                Chart.Text(new Point((x + 18 + left) / 2, pos), v.ToString("G3", Numbers.Invariant) +
                    (row.Channel.IsDirection() || row.Channel == Channel.Angle || row.Channel == Channel.RwaAngle ? "°" : ""), exporting ? 14 : 12, ink.Muted);
            }
        }

        readonly Dictionary<Layer,double[]> errors = new Dictionary<Layer,double[]>();
        double RwaPeak()
        {
            double peak = 0;
            foreach (var l in visible)
            {
                if (l.Run == null || l.Run.Rwa == null) continue;
                var values = errors[l] = new double[l.Data.Count];
                for (int i=0;i<values.Length;i++)
                {
                    double v = values[i] = l.Run.RwaAngle(l.Data.Time(i));
                    if (!double.IsNaN(v)) peak = Math.Max(peak,v);
                }
            }
            if (peak < 1e-9) return 1;
            double unit = Math.Pow(10,Math.Floor(Math.Log10(peak)));
            return Math.Min(180,Math.Ceiling(peak/unit)*unit);
        }

        void RwaTrace(Row row, Layer layer)
        {
            var points = new List<Point>();
            var values = errors[layer];
            string color = ink.Colors[layer.VectorColor];
            for (int i=0;i<values.Length;i++)
            {
                if (double.IsNaN(values[i]))
                {
                    Chart.Path(points,color,1.8);
                    points.Clear();
                }
                else points.Add(new Point(X(layer.Offset+layer.Data.Time(i)),row.Y(values[i])));
            }
            Chart.Path(points,color,1.8);
        }

        static double Field(Channel channel, V value)
        {
            return WaveStroke.Get(value, (int)channel - (int)Channel.Bx);
        }

        double FieldPeak(Channel c)
        {
            double max = 0;
            foreach (var layer in visible)
            {
                if (layer.Run == null) continue;
                var s = layer.Run.Sequence;
                Track data;
                if (!fields.TryGetValue(layer, out data))
                    fields[layer] = data = scene.Frame.Fields(s);
                for (int i = 0; i < data.Count; ++i)
                    max = Math.Max(max, Math.Abs(Field(c, data.At(i))));
                if (s.Mode == Sampling.Hold)
                    for (int i = 1; i < s.Input.Count; ++i)
                        max = Math.Max(max, Math.Abs(Field(c, scene.Frame.Field(s, s.Input.At(i - 1), s.Input.Time(i)))));
            }
            return max > 0 ? max : 1;
        }

        void FieldTrace(Row row, Layer layer)
        {
            var s = layer.Run.Sequence;
            Track data = fields[layer];
            var points = new List<Point>();
            string color = ink.Colors[layer.Color];
            int edge = 1;
            for (int i = 0; i < data.Count; ++i)
            {
                double t = data.Time(i);
                var p = new Point(X(t + layer.Offset), row.Y(Field(row.Channel, data.At(i))));
                if (layer.Stroke == Stroke.Points) Chart.Circle(p, 2.7, color);
                else
                {
                    if (s.Mode == Sampling.Hold && edge < s.Input.Count && t == s.Input.Time(edge))
                    {
                        // A held envelope still rotates up to the left limit of a lab-frame edge.
                        var before = scene.Frame.Field(s, s.Input.At(edge - 1), t);
                        points.Add(new Point(p.X, row.Y(Field(row.Channel, before))));
                        edge++;
                    }
                    points.Add(p);
                }
            }
            Chart.Path(points, color, 1.8, layer.Stroke == Stroke.Dashed);
            if (s.IdealPi && row.Channel == Channel.Bx)
                WavePicture.Impulse(Chart,X(layer.Offset+s.Midpoint),row.Top,row.Bottom,ink.Polar);
        }

        // Linear XYZ can cross the origin between samples. For azimuth the
        // equivalent singularity is the origin of the XY projection (a pole).
        static double OriginCrossing(Channel channel, V from, V to)
        {
            if (channel == Channel.Phi) from.Z = to.Z = 0;
            if (V.DotProduct(from, to) >= 0) return double.NaN;
            double a = from.Length, b = to.Length;
            if (V.CrossProduct(from, to).Length > 1e-14 * a * b) return double.NaN;
            return a / (a + b);
        }

        void Trace(Row row, Layer layer, int axis = -1)
        {
            var data = layer.Path(scene.Frame);
            string color = ink.Colors[axis < 0 ? layer.VectorColor : axis];
            bool dots = layer.Stroke == Stroke.Points || data.Count == 1;
            bool linear = layer.Sampling == Sampling.Linear;
            var points = new List<Point>();
            Action finish = () => {
                if (points.Count == 1) Chart.Circle(points[0], 2.7, color);
                else if (points.Count > 1) Chart.Path(points, color, 1.8, layer.Stroke == Stroke.Dashed);
                points.Clear();
            };

            double previous = double.NaN, previousY = 0;
            Action<double, V> add = (x, value) => {
                double v = axis < 0 ? Figure.Measure(row.Channel, value, new V()) : WaveStroke.Get(value,axis);
                if (!linear && points.Count > 0) points.Add(new Point(x, points[points.Count - 1].Y));
                if (double.IsNaN(v)) { finish(); return; }
                if (dots) { Chart.Circle(new Point(x, row.Y(v)), 2.7, color); return; }
                if (row.Channel == Channel.Phi && points.Count > 0 && Math.Abs(previous - v) > 180)
                {
                    // A crossing of +X continues on the opposite edge of the plot.
                    if (linear)
                    {
                        double x0 = points[points.Count - 1].X;
                        double at = x0 + (x - x0) * previousY / (previousY - value.Y);
                        double edge = previous > 180 ? 360 : 0;
                        points.Add(new Point(at, row.Y(edge)));
                        finish();
                        points.Add(new Point(at, row.Y(360 - edge)));
                    }
                    else finish();
                }
                points.Add(new Point(x, row.Y(v)));
                previous = v;
                previousY = value.Y;
            };

            double leftX = 0;
            for (int i = 0; i < data.Count; ++i)
            {
                double rightX = X(data.Time(i) + layer.Offset);
                var b = data.At(i);
                if (layer.Run!=null && layer.Run.Sequence.IdealPi && data.Time(i)==layer.Run.Sequence.Midpoint)
                {
                    // Draw the discontinuity at the exact timestamp. Do not
                    // interpolate spurious intermediate spin directions.
                    var post = layer.Run.Value(data.Time(i));
                    add(rightX,scene.Frame.At(new V(post.X,-post.Y,-post.Z),data.Time(i)));
                    finish();
                }
                else if (i > 0 && !dots && linear && (row.Channel.IsDirection() || row.Channel == Channel.Length))
                {
                    // Nonlinear measurements must be derived from the interpolated
                    // vector. Keep every source sample and refine sparse intervals.
                    var a = data.At(i - 1);
                    double crossing = row.Channel.IsDirection() ? OriginCrossing(row.Channel, a, b) : double.NaN;
                    if (!double.IsNaN(crossing))
                    {
                        // Direction is constant on each side. Avoid deriving an
                        // arbitrary angle from rounding error at the crossing.
                        double at = leftX + (rightX - leftX) * crossing;
                        if (at - leftX > 2) add(at - 2, a);
                        finish();
                        if (rightX - at > 2) add(at + 2, b);
                    }
                    else
                    {
                        int steps = (int)Math.Ceiling((rightX - leftX) / 2);
                        for (int step = 1; step < steps; ++step)
                        {
                            double u = (double)step / steps;
                            double t = data.Time(i - 1) + (data.Time(i) - data.Time(i - 1)) * u;
                            add(leftX + (rightX - leftX) * u, scene.Frame.Moving ?
                                scene.Frame.Value(layer, t + layer.Offset) : a + (b - a) * u);
                        }
                    }
                }
                add(rightX, b);
                leftX = rightX;
            }
            finish();
        }

        void Comparison(Row row)
        {
            if (times == null)
            {
                times = new SortedSet<double>();
                int steps = (int)Math.Ceiling(span * 2);
                for (int i = 0; i <= steps; i++) times.Add(start + duration * ((double)i / steps));
                foreach (var layer in visible.Take(2))
                {
                    var data = layer.Path(scene.Frame);
                    for (int i = 0; i < data.Count; ++i) times.Add(data.Time(i) + layer.Offset);
                }
            }
            var points = new List<Point>();
            foreach (double time in times)
            {
                double v = Figure.Measure(row.Channel, scene.Frame.Value(visible[0], time), scene.Frame.Value(visible[1], time));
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
                        double v;
                        if (row.Channel == Channel.XYZ)
                        {
                            V vector = scene.Frame.Value(layer,time);
                            double stamp = layer.Stroke == Stroke.Points && layer.Sampling == Sampling.Hold ?
                                layer.Data.Time(layer.Data.Index(layer.Local(time))) + layer.Offset :
                                Numbers.Clamp(time,layer.Start,layer.End);
                            for (int k = 0; k < 3; k++)
                                art.Circle(new Point(X(stamp),row.Y(WaveStroke.Get(vector,k))),3.2,ink.Paper,ink.Colors[k],1.8);
                            continue;
                        }
                        if (row.Channel == Channel.RwaAngle)
                        {
                            if (!errors.ContainsKey(layer)) continue;
                            v = layer.Run.RwaAngle(layer.Local(time));
                        }
                        else if (row.Channel.IsField())
                        {
                            if (layer.Run == null) continue;
                            var s = layer.Run.Sequence;
                            double local = layer.Local(time);
                            v = Field(row.Channel, scene.Frame.Field(s, s.Input.Sample(local, s.Mode), local));
                        }
                        else v = Figure.Measure(row.Channel, scene.Frame.Value(layer, time),
                            row.Comparison ? scene.Frame.Value(visible[1], time) : new V());
                        if (!double.IsNaN(v))
                        {
                            double t = row.Comparison ? time : Numbers.Clamp(time, layer.Start, layer.End);
                            if (!row.Comparison && layer.Stroke == Stroke.Points && layer.Sampling == Sampling.Hold)
                                t = layer.Data.Time(layer.Data.Index(layer.Local(time))) + layer.Offset;
                            art.Circle(new Point(X(t), row.Y(v)), 3.7, exporting ? ink.Paper : ink.Panel,
                                row.Comparison ? ink.Accent : ink.Colors[row.Channel.IsField() ? layer.Color : layer.VectorColor], 2);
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

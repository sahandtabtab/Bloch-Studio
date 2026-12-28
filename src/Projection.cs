using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using V = System.Windows.Media.Media3D.Vector3D;

namespace Bloch
{
    sealed partial class Projection
    {
        public const double Size = 640;
        public static readonly Point Center = new Point(Size / 2, Size / 2);
        readonly V right, down;
        readonly double radius, zoom;
        readonly Palette colors;
        readonly Artwork art;
        readonly List<Point> labels = new List<Point>();
        static readonly V X = new V(1, 0, 0), Y = new V(0, 1, 0), Z = new V(0, 0, 1);

        public Projection(Camera camera, Palette colors, Artwork art)
        {
            right = new V(-Math.Sin(camera.Yaw), Math.Cos(camera.Yaw), 0);
            down = new V(Math.Sin(camera.Pitch) * Math.Cos(camera.Yaw),
                         Math.Sin(camera.Pitch) * Math.Sin(camera.Yaw), -Math.Cos(camera.Pitch));
            zoom = camera.Zoom;
            radius = 242 * zoom;
            this.art = art;
            this.colors = colors;
        }

        public Point Project(V v)
        {
            return Center + new Vector(V.DotProduct(v, right), V.DotProduct(v, down)) * radius;
        }

        // Start at the limb in this plane, then advance toward the viewer for the solid half.
        void Section(V u, V v, double strength)
        {
            var eye = V.CrossProduct(down, right);
            double a = V.DotProduct(eye, u), b = V.DotProduct(eye, v);
            double length = Math.Sqrt(a * a + b * b);
            if (length < .001) return;
            var near = (a * u + b * v) / length;
            var limb = (b * u - a * v) / length;
            var front = new Point[161];
            var back = new Point[161];
            for (int i = 0; i < front.Length; ++i)
            {
                double angle = Math.PI * i / (front.Length - 1);
                var edge = Math.Cos(angle) * limb;
                var depth = Math.Sin(angle) * near;
                front[i] = Project(edge + depth);
                back[i] = Project(edge - depth);
            }
            art.Path(back, colors.Tone(colors.Ink, .62 * strength), 1.25, true);
            art.Path(front, colors.Tone(colors.Ink, strength), 1.25);
        }

        void Arrow(Point end, string color, double width, double head)
        {
            var along = end - Center;
            if (along.Length < .001) return;
            head = Math.Min(head, along.Length * .48);
            along.Normalize();
            var across = new Vector(-along.Y, along.X) * (head * .28);
            var neck = end - along * head;
            art.Line(Center, neck + along * (head * .3), color, Math.Min(width, head * .4));
            art.Path(new[] { end, neck + across, neck + along * (.13 * head), neck - across }, null, 0, false, color);
        }

        void Label(Point p, string value)
        {
            if (labels.Any(q => (p - q).Length < 32)) return;
            labels.Add(p);
            art.Text(p, value, 25, colors.Ink, value.Length == 1);
        }

        void Axis(V dir, string name, bool labelsOn)
        {
            Vector displacement = Project(dir) - Center;
            if (displacement.Length < .17 * radius) return;
            art.Line(Center - displacement, Center, colors.Tone(colors.Ink, .41), 1.1, true);
            Arrow(Center + displacement * 1.105, colors.Tone(colors.Ink, .86), 1.3, 14);
            if (!labelsOn) return;
            double length = displacement.Length * 1.105 + 23;
            if (Math.Abs(length - radius) < 20) length = radius + 22;
            displacement.Normalize();
            Label(Center + displacement * length, name);
            if (dir == Z) Label(Center - displacement * length, "|1⟩");
        }

        internal static void Bounds(Layer layer, Track data, double time, out int start, out int last)
        {
            double now = layer.Local(time);
            last = layer.Trail == Trail.Entire ? data.Count - 1 : data.Index(now);
            start = 0;
            if (layer.Trail == Trail.Recent)
            {
                double cutoff = now - (data.End - data.Start) * .2;
                start = data.Index(cutoff);
                if (start < last && data.Time(start) < cutoff) start++;
            }
        }

        internal void Trace(Layer layer, ReferenceFrame frame, int start, int last, double? time)
        {
            var color = colors.Colors[layer.VectorColor];
            var data = layer.TrailPath(frame,zoom);
            if (layer.Stroke == Stroke.Points)
            {
                for (int i = start; i <= last; ++i)
                    art.Circle(Project(data.At(i) * layer.Scale), 4.1 * layer.Width, color);
            }
            else
            {
                bool interpolate = time.HasValue && layer.Trail != Trail.Entire &&
                    layer.Sampling == Sampling.Linear && layer.Local(time.Value) > data.Time(last);
                var points = new Point[last - start + (interpolate ? 2 : 1)];
                for (int i = start; i <= last; ++i) points[i - start] = Project(data.At(i) * layer.Scale);
                if (interpolate) points[points.Length - 1] = Project(frame.Value(layer, time.Value) * layer.Scale);
                if (layer.Run != null && layer.Run.Sequence.IdealPi)
                {
                    int flip = data.Index(layer.Run.Sequence.Midpoint);
                    if (flip > start && flip <= last)
                    {
                        art.Path(points.Take(flip-start),color,2.65*layer.Width,layer.Stroke==Stroke.Dashed);
                        points = points.Skip(flip-start).ToArray();
                    }
                }
                art.Path(points, color, 2.65 * layer.Width, layer.Stroke == Stroke.Dashed);
            }
        }

        void Marker(Layer layer, double time, bool projection, ReferenceFrame frame)
        {
            if (layer.Run != null) PulseMarks(layer,frame,time);
            if (layer.Run != null && layer.Run.Members.Length > 1 && layer.Members != SpinStyle.Mean)
            {
                var run = layer.Run;
                double t = layer.Local(time);
                int index = run.Mean.Index(t);
                for (int j = 0; j < run.Members.Length; j++)
                {
                    var end = Project(frame.At(run.Spin(j, index, t), t) * layer.Scale);
                    string shade = colors.Ramp(run.Position(j, layer.Gradient));
                    if (layer.Members == SpinStyle.Vectors) Arrow(end, shade, 1.15, 10);
                    else
                    {
                        if (layer.Members == SpinStyle.Fan && j % ((run.Members.Length+39)/40) == 0)
                            art.Line(Center,end,colors.Tone(shade,.43),1.05);
                        art.Circle(end, layer.Members == SpinStyle.Fan ? 2.8 : 3.5, shade);
                    }
                }
            }
            string color = colors.Colors[layer.VectorColor];
            var v = frame.Value(layer, time) * layer.Scale;
            var p = Project(v);
            if ((layer.PinFinal || layer.Forecast) && layer.Run != null)
                art.Circle(Project(frame.Value(layer, layer.End) * layer.Scale), 7, null, color, 1.8);
            if (projection)
            {
                var xy = Project(new V(v.X, v.Y, 0));
                art.Path(new[] { Center, xy, p }, colors.Tone(color, .6), 1.6, true);
                art.Circle(xy, 3.4, color);
            }
            if (layer.Arrow) Arrow(p, color, 4.4 * layer.Width, 24 * layer.Width);
            if (layer.Tip || (layer.Arrow && (Center - p).Length < .001)) art.Circle(p, 4 * layer.Width, color);
        }

        internal void Background(Figure f, bool transparent)
        {
            labels.Clear();
            if (!transparent)
                art.Path(new[] { new Point(), new Point(Size, 0), new Point(Size, Size), new Point(0, Size) },
                    null, 0, false, colors.Paper);
            art.Circle(Center, radius, transparent ? null : colors.Shell, colors.Tone(colors.Ink, .86), 1.35);
            if (f.Grid)
            {
                Section(Y, Z, .28);
                Section(Z, X, .28);
            }
            if (f.Equator) Section(X, Y, .66);
            if (f.Axes && radius > 1)
            {
                bool show = f.Labels && radius > 30;
                Axis(Z, "|0⟩", show);
                Axis(X, "x", show);
                Axis(Y, "y", show);
            }
        }

        public static Artwork Compose(Figure f, bool transparent = false)
        {
            var colors = new Palette(f);
            var art = new Artwork(Size, Size);
            var lens = new Projection(f.View, colors, art);
            lens.Background(f, transparent);
            foreach (var l in f.Layers.Where(l => l.Visible && l.Trail != Trail.None))
            {
                int start, last;
                if (f.Frame.Nearby(l.Run)) continue;
                Bounds(l, l.TrailPath(f.Frame,f.View.Zoom), f.Time, out start, out last);
                lens.Trace(l, f.Frame, start, last, f.Time);
            }
            lens.Markers(f, transparent);
            if (f.WavePlacement == 2) WavePicture.Draw(f,art,colors,true,0,transparent);
            return art;
        }
    }
}

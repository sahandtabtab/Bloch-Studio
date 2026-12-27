using System;
using System.Collections.Generic;
using System.Windows;
using V = System.Windows.Media.Media3D.Vector3D;

namespace Bloch
{
    // Radians in the data frame, independent of display scale and camera.
    struct PolarAngles
    {
        public readonly double Theta, Phi;

        public PolarAngles(V value)
        {
            Theta = Phi = double.NaN;
            double scale = Math.Max(Math.Abs(value.Z), Math.Max(Math.Abs(value.X), Math.Abs(value.Y)));
            if (scale == 0) return;
            double x = value.X / scale, y = value.Y / scale, z = value.Z / scale;
            double xy = Math.Sqrt(x * x + y * y);
            Theta = Math.Atan2(xy, z);
            // A nominal pole may contain a residual sin(π) from the source.
            if (xy < 1e-14) return;
            Phi = Math.Atan2(y, x);
            if (Phi < 0) Phi += 2 * Math.PI;
        }

        public static string Degrees(double radians)
        {
            if (double.IsNaN(radians)) return "—";
            double degrees = Math.Round(radians * 180 / Math.PI, 1);
            return (degrees == 360 ? 0 : degrees).ToString("0.0", Numbers.Invariant) + "°";
        }
    }

    sealed partial class Projection
    {
        // An indicator and its number share the same projected angular bisector.
        sealed class AngleArc
        {
            readonly Vector u, v;
            readonly double angle, halfWidth;
            readonly string color, text;
            public Point Label;

            public AngleArc(Projection lens, V start, V toward, double angle, double size, string color)
            {
                this.angle = angle;
                this.color = color;
                text = PolarAngles.Degrees(angle);
                halfWidth = text.Length * 5 + 2;
                u = lens.Project(start * (size / lens.radius)) - Center;
                v = lens.Project(toward * (size / lens.radius)) - Center;
                Label = At(.5);
                // If the whole arc fits under the number, tuck it just above or
                // below the midpoint. Ease back onto the arc as it grows.
                var a = At(0) - Label;
                var b = At(1) - Label;
                double extent = Math.Max(Math.Max(Math.Abs(a.X), Math.Abs(b.X)) / halfWidth,
                                         Math.Max(Math.Abs(a.Y), Math.Abs(b.Y)) / 10);
                Label.Y += (start == Z ? -14 : 14) * Numbers.Clamp(2 - extent, 0, 1);
            }

            Point At(double fraction)
            {
                double t = angle * fraction;
                return Center + u * Math.Cos(t) + v * Math.Sin(t);
            }

            public void Draw(Artwork art)
            {
                if (angle < 1e-8) return;
                int segments = (int)Math.Ceiling(angle * 24);
                // Leave a small gap for the digits even on a transparent background.
                var points = new List<Point>(segments + 1);
                for (int i = 0; i <= segments; ++i)
                {
                    var p = At((double)i / segments);
                    if (Math.Abs(p.X - Label.X) > halfWidth || Math.Abs(p.Y - Label.Y) > 10)
                        points.Add(p);
                    else if (points.Count > 0)
                    {
                        art.Path(points, color, 2.2);
                        points.Clear();
                    }
                }
                art.Path(points, color, 2.2);
                if (points.Count > 0) art.Circle(points[points.Count - 1], 3, color);
            }

            public void Number(Artwork art, string halo)
            {
                art.Text(Label, text, 20, color, halo: halo);
            }
        }

        internal void Markers(Figure f, bool transparent)
        {
            AngleArc polar = null, azimuth = null;
            if (f.Angles && f.Active.Visible)
            {
                V value = f.Frame.Value(f.Active, f.Time);
                var angles = new PolarAngles(value);
                if (!double.IsNaN(angles.Theta))
                {
                    bool atPole = double.IsNaN(angles.Phi);
                    // Either pole has no preferred meridian. Use the view's horizontal
                    // direction for the polar arc, and omit the undefined azimuth.
                    var radial = atPole ? right : new V(Math.Cos(angles.Phi), Math.Sin(angles.Phi), 0);
                    double length = value.Length * f.Active.Scale;
                    double size = Math.Min(76, Math.Min(.30, .65 * length) * radius);
                    polar = new AngleArc(this, Z, radial, angles.Theta, size, colors.Polar);
                    if (!atPole)
                    {
                        double width = Math.Min(112, .45 * radius);
                        double projected = length * Math.Sin(angles.Theta) * radius;
                        if (!f.Projection || projected < width)
                        {
                            Point from = f.Projection ? Project(radial * (projected / radius)) : Center;
                            art.Line(from, Project(radial * (width / radius)), colors.Muted, 1.2, true);
                        }
                        azimuth = new AngleArc(this, X, Y, angles.Phi, width, colors.Azimuth);
                        SeparateLabels(polar, azimuth);
                        azimuth.Draw(art);
                    }
                    polar.Draw(art);
                }
            }
            foreach (var layer in f.Layers)
                if (layer.Visible) Marker(layer, f.Time, f.Projection, f.Frame);
            string halo = transparent ? null : colors.Shell;
            if (polar != null) polar.Number(art, halo);
            if (azimuth != null) azimuth.Number(art, halo);
        }

        static void SeparateLabels(AngleArc polar, AngleArc azimuth)
        {
            // At edge-on views two different arcs can project onto the same pixels.
            var d = azimuth.Label - polar.Label;
            if (Math.Abs(d.X) >= 59 || Math.Abs(d.Y) >= 24) return;
            double shift = (24 - Math.Abs(d.Y)) / 2;
            var delta = new Vector(0, d.Y < 0 ? -shift : shift);
            polar.Label -= delta;
            azimuth.Label += delta;
        }
    }
}

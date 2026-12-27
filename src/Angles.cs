using System;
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
        // Draw the same transient geometry on top of cached preview trails and in every export.
        internal void Markers(Figure f, bool transparent)
        {
            bool annotate = f.Angles && f.Active.Visible;
            V value = annotate ? f.Active.Value(f.Time) : new V();
            var angles = new PolarAngles(value);
            if (annotate && !double.IsNaN(angles.Phi)) AngleArcs(angles, value, f.Active.Scale, f.Projection);
            foreach (var layer in f.Layers)
                if (layer.Visible) Marker(layer, f.Time, f.Projection);
            if (annotate) AngleLabel(angles, Project(value * f.Active.Scale), f.Active, transparent);
        }

        void AngleArcs(PolarAngles angles, V value, double scale, bool projection)
        {
            var radial = new V(Math.Cos(angles.Phi), Math.Sin(angles.Phi), 0);
            double length = value.Length * scale;
            // Bound the radii in screen space for both mixed states and zoomed views.
            double polar = Math.Min(76, Math.Min(.30, .65 * length) * radius);
            double azimuth = Math.Min(112, .45 * radius);
            if (azimuth < 4) return;
            double projected = length * Math.Sin(angles.Theta) * radius;
            var foot = Project(radial * (azimuth / radius));
            if (!projection || projected < azimuth)
            {
                var from = projection ? Project(radial * (projected / radius)) : Center;
                art.Line(from, foot, colors.Muted, 1.2, true);
            }
            Arc(X, Y, angles.Phi, azimuth, colors.Colors[3]);
            Arc(Z, radial, angles.Theta, polar, colors.Colors[1]);
        }

        void Arc(V start, V toward, double angle, double size, string color)
        {
            if (size < 2 || angle * size < .5) return;
            var u = Project(start * (size / radius)) - Center;
            var v = Project(toward * (size / radius)) - Center;
            int segments = (int)Math.Ceiling(angle * 24);
            var points = new Point[segments + 1];
            for (int i = 0; i <= segments; ++i)
            {
                double t = angle * i / segments;
                points[i] = Center + u * Math.Cos(t) + v * Math.Sin(t);
            }
            art.Path(points, color, 2.2);
            art.Circle(points[segments], 3, color);
        }

        const double HalfWidth = 55, HalfHeight = 28;

        static Point NearestEdge(Point at, Point p)
        {
            return new Point(Numbers.Clamp(p.X, at.X - HalfWidth, at.X + HalfWidth),
                             Numbers.Clamp(p.Y, at.Y - HalfHeight, at.Y + HalfHeight));
        }

        static Point InsideFrame(Point p)
        {
            return new Point(Numbers.Clamp(p.X, 64, Size - 64), Numbers.Clamp(p.Y, 42, Size - 42));
        }

        Point LabelPosition(Point tip)
        {
            // Move continuously with the arrow, slightly ahead of its projected
            // bearing. A discrete choice of quadrants makes text jump during play.
            var radial = tip - Center;
            if (radial.Length < 1e-8) radial = new Vector(0, -1);
            radial.Normalize();
            var tangent = new Vector(-radial.Y, radial.X);
            var at = InsideFrame(tip + radial * 102 + new Vector(144 * tangent.X, 115 * tangent.Y));

            // Slide around nearby axis and state labels. Ease the offset out over
            // one label width so the text doesn't snap back after passing an axis.
            foreach (var label in labels)
            {
                var normal = label - Center;
                double distance = normal.Length;
                normal.Normalize();
                if (distance > Size / 2 - 100) normal = -normal;
                double along = Vector.Multiply(normal, at - label);
                double side = Math.Abs(Vector.CrossProduct(normal, at - label));
                double gap = Math.Abs(normal.X) * HalfWidth + Math.Abs(normal.Y) * HalfHeight + 20;
                double width = Math.Abs(normal.Y) * HalfWidth + Math.Abs(normal.X) * HalfHeight + 20;
                if (along < gap && side < width + HalfWidth)
                {
                    double weight = Numbers.Clamp((width + HalfWidth - side) / HalfWidth, 0, 1)
                        * Numbers.Clamp((along + gap + 75) / 75, 0, 1);
                    at = InsideFrame(at + normal * (weight * (gap - along)));
                }
            }
            if ((NearestEdge(at, tip) - tip).Length < 12)
                at = InsideFrame(tip - radial * 110 + tangent * 80);
            return at;
        }

        void AngleLabel(PolarAngles angles, Point tip, Layer layer, bool transparent)
        {
            // When zoom crops the tip, point to its direction at the viewport edge.
            var r = tip - Center;
            double extent = Math.Max(Math.Abs(r.X), Math.Abs(r.Y));
            if (extent > Size / 2) tip = Center + r * ((Size / 2) / extent);
            Point at = LabelPosition(tip);
            var leader = at - tip;
            double ratio = Math.Max(Math.Abs(leader.X) / HalfWidth, Math.Abs(leader.Y) / HalfHeight);
            if (ratio > 1)
            {
                var edge = at - leader / ratio;
                leader.Normalize();
                art.Line(tip + leader * 7, edge, colors.Colors[layer.Color], 1.1);
            }
            string halo = transparent ? null : (at - Center).Length < radius ? colors.Shell : colors.Paper;
            art.Text(at - new Vector(0, 12), "θ = " + PolarAngles.Degrees(angles.Theta), 21, colors.Colors[1], halo: halo);
            art.Text(at + new Vector(0, 12), "φ = " + PolarAngles.Degrees(angles.Phi), 21, colors.Colors[3], halo: halo);
        }
    }
}

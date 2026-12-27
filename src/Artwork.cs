using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace Bloch
{
    sealed class Palette
    {
        public readonly string Paper, Panel, Ink, Muted, Rule, Shell, Accent, Hover, Control;
        public readonly string[] Colors;
        public string Polar { get { return Colors[1]; } }
        public string Azimuth { get { return Colors[3]; } }
        public readonly bool Dark, Minimal;
        public Palette(Figure f) : this(f.Dark, f.Minimal) { }
        public Palette(bool dark, bool minimal = false)
        {
            Dark = dark;
            Minimal = minimal;
            if (minimal)
            {
                Paper = Panel = Shell = dark ? "#141414" : "#F8F8F8";
                Ink = dark ? "#F2F2F2" : "#171717";
                Muted = dark ? "#AAAAAA" : "#575757";
                Rule = Tone(Ink, .14);
                Control = Tone(Ink, .04);
                Hover = Tone(Ink, .095);
                Accent = dark ? "#C4C4C4" : "#393939";
                Colors = new[] { Ink, Muted, Tone(Ink, .84), Tone(Ink, .54), Tone(Ink, .75), Tone(Ink, .45) };
                return;
            }
            Paper = dark ? "#121619" : "#FAF9F4";
            Panel = dark ? "#191E22" : "#FFFEFA";
            Ink = dark ? "#F2F1E8" : "#18293B";
            Muted = dark ? "#A9B5BE" : "#546577";
            Rule = dark ? "#3B454C" : "#DADDD9";
            Shell = dark ? "#1A1E21" : "#F3F2ED";
            Hover = dark ? "#243949" : "#E7F0F7";
            Control = dark ? "#253039" : "#F2F2ED";
            Colors = dark ? new[] { "#78D2F4", "#FFBC76", "#C7ABFF", "#80DFBC", "#FF9EA7", "#C0CBD3" }
                          : new[] { "#075FA4", "#B8620A", "#784B9F", "#087661", "#B64256", "#607080" };
            Accent = Colors[0];
        }

        public static Color Rgb(string color)
        {
            return Color.FromRgb(Convert.ToByte(color.Substring(1, 2), 16), Convert.ToByte(color.Substring(3, 2), 16),
                Convert.ToByte(color.Substring(5, 2), 16));
        }

        public string Tone(string color, double strength)
        {
            return Blend(Paper, color, strength);
        }

        static string Blend(string from, string to, double strength)
        {
            var fg = Rgb(to);
            var bg = Rgb(from);
            Func<byte, byte, byte> mix = (a, b) => (byte)Math.Round(a * strength + b * (1 - strength));
            return string.Format("#{0:X2}{1:X2}{2:X2}", mix(fg.R, bg.R), mix(fg.G, bg.G), mix(fg.B, bg.B));
        }

        readonly string[] ramp = new string[65];
        public string Ramp(double fraction)
        {
            int i = (int)Math.Round(Numbers.Clamp(fraction, 0, 1) * 64);
            if (ramp[i] == null)
                ramp[i] = Minimal ? Tone(Ink, .24 + .68 * i / 64) :
                    i < 32 ? Blend(Colors[2], Colors[3], i / 32.0) : Blend(Colors[3], Colors[1], (i - 32) / 32.0);
            return ramp[i];
        }

        public static SolidColorBrush Brush(string hex)
        {
            var brush = new SolidColorBrush(Rgb(hex));
            brush.Freeze();
            return brush;
        }
    }

    // Device-independent primitives, in the same logical units for every renderer.
    sealed class Mark
    {
        public Point[] Points;
        public string Stroke, Fill, Text;
        public double Weight, Radius, Size;
        public bool Dashed, Italic;

        public FormattedText Label()
        {
            var face = new Typeface(new FontFamily("Cambria, Cambria Math, Times New Roman"),
                Italic ? FontStyles.Italic : FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            return new FormattedText(Text, Numbers.Invariant, FlowDirection.LeftToRight, face, Size, Palette.Brush(Fill), 1.0);
        }

        public Point TopLeft(FormattedText label)
        {
            return new Point(Points[0].X - label.Width / 2, Points[0].Y - label.Height / 2);
        }
    }

    // Reuse WPF drawing resources for a single preview or export. Frozen objects
    // can be shared by the many small drawings that make up a frame.
    sealed class DrawingCache
    {
        readonly Dictionary<string, Brush> brushes = new Dictionary<string, Brush>();
        readonly Dictionary<string, List<Pen>> pens = new Dictionary<string, List<Pen>>();

        public Brush Fill(string color)
        {
            if (color == null) return null;
            Brush brush;
            if (!brushes.TryGetValue(color, out brush)) brushes[color] = brush = Palette.Brush(color);
            return brush;
        }

        public Pen Stroke(Mark item)
        {
            if (item.Stroke == null) return null;
            List<Pen> set;
            if (!pens.TryGetValue(item.Stroke, out set)) pens[item.Stroke] = set = new List<Pen>();
            foreach (var existing in set)
                if (existing.Thickness == item.Weight && (existing.DashStyle != DashStyles.Solid) == item.Dashed)
                    return existing;
            var pen = new Pen(Fill(item.Stroke), item.Weight) {
                StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round
            };
            if (item.Dashed) pen.DashStyle = new DashStyle(new[] { 4.0, 4.0 }, 0);
            pen.Freeze();
            // Short arrows can have a different width on every frame.
            if (set.Count < 16) set.Add(pen);
            return pen;
        }
    }

    sealed class Artwork
    {
        public readonly List<Mark> Marks = new List<Mark>();
        public readonly double Width, Height;
        public Artwork(double width, double height) { Width = width; Height = height; }

        public void Path(IEnumerable<Point> points, string stroke, double width, bool dash = false, string fill = null)
        {
            var array = points as Point[] ?? points.ToArray();
            if (array.Length > 1)
                Marks.Add(new Mark { Points = array, Stroke = stroke, Weight = width, Dashed = dash, Fill = fill });
        }

        public void Line(Point a, Point b, string stroke, double width, bool dash = false)
        {
            Path(new[] { a, b }, stroke, width, dash);
        }

        public void Circle(Point center, double radius, string fill, string stroke = null, double weight = 0)
        {
            Marks.Add(new Mark { Points = new[] { center }, Radius = radius, Fill = fill, Stroke = stroke, Weight = weight });
        }

        public void Text(Point p, string text, double size, string fill, bool italic = false, string halo = null)
        {
            Marks.Add(new Mark { Points = new[] { p }, Text = text, Size = size, Fill = fill, Italic = italic,
                Stroke = halo, Weight = halo == null ? 0 : 4 });
        }

        public DrawingGroup Drawing(DrawingCache cache = null, Dictionary<string, FormattedText> axisLabels = null)
        {
            var group = new DrawingGroup();
            using (var dc = group.Open()) Draw(dc, cache, axisLabels);
            group.Freeze();
            return group;
        }

        public void Draw(DrawingContext dc, DrawingCache cache = null, Dictionary<string, FormattedText> axisLabels = null)
        {
            if (cache == null) cache = new DrawingCache();
            foreach (var item in Marks)
            {
                var p = item.Points;
                if (item.Text != null)
                {
                    FormattedText text;
                    if (axisLabels == null) text = item.Label();
                    else if (!axisLabels.TryGetValue(item.Text, out text)) axisLabels[item.Text] = text = item.Label();
                    Point origin = item.TopLeft(text);
                    if (item.Stroke != null) dc.DrawGeometry(null, cache.Stroke(item), text.BuildGeometry(origin));
                    dc.DrawText(text, origin);
                    continue;
                }
                Pen pen = cache.Stroke(item);
                if (item.Radius > 0) dc.DrawEllipse(cache.Fill(item.Fill), pen, p[0], item.Radius, item.Radius);
                else if (p.Length == 2) dc.DrawLine(pen, p[0], p[1]);
                else
                {
                    var path = new StreamGeometry();
                    using (var ctx = path.Open())
                    {
                        ctx.BeginFigure(p[0], item.Fill != null, item.Fill != null);
                        ctx.PolyLineTo(new ArraySegment<Point>(p, 1, p.Length - 1), true, false);
                    }
                    path.Freeze();
                    dc.DrawGeometry(cache.Fill(item.Fill), pen, path);
                }
            }
        }
    }
}

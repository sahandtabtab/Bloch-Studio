using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml;

namespace Bloch
{
    static class Export
    {
        static string N(double n) { return n.ToString("0.#####", Numbers.Invariant); }
        static string Pair(Point p) { return N(p.X) + " " + N(p.Y); }

        public static void Svg(Artwork art, Stream output, double mm)
        {
            const string ns = "http://www.w3.org/2000/svg";
            using (var xml = XmlWriter.Create(output, new XmlWriterSettings { Indent = true, Encoding = new UTF8Encoding(false) }))
            {
                xml.WriteStartElement("svg", ns);
                Action<string, string> set = xml.WriteAttributeString;
                set("viewBox", "0 0 " + N(art.Width) + " " + N(art.Height));
                set("width", N(mm) + "mm");
                set("height", N(mm * art.Height / art.Width) + "mm");
                set("stroke-linecap", "round");
                set("stroke-linejoin", "round");
                foreach (var m in art.Marks)
                {
                    var p = m.Points[0];
                    if (m.Text != null)
                    {
                        xml.WriteStartElement("text", ns);
                        var label = m.Label();
                        set("x", N(p.X));
                        set("y", N(m.TopLeft(label).Y + label.Baseline));
                        set("font-family", "Cambria, Cambria Math, serif");
                        set("font-size", N(m.Size));
                        set("text-anchor", "middle");
                        if (m.Italic) set("font-style", "italic");
                    }
                    else if (m.Radius > 0)
                    {
                        xml.WriteStartElement("circle", ns);
                        set("cx", N(p.X));
                        set("cy", N(p.Y));
                        set("r", N(m.Radius));
                    }
                    else
                    {
                        xml.WriteStartElement("path", ns);
                        set("d", "M" + string.Join(" L", m.Points.Select(Pair)) + (m.Fill == null ? "" : " Z"));
                    }
                    set("fill", m.Fill ?? "none");
                    if (m.Stroke != null)
                    {
                        set("stroke", m.Stroke);
                        set("stroke-width", N(m.Weight));
                        if (m.Dashed) set("stroke-dasharray", N(4 * m.Weight) + " " + N(4 * m.Weight));
                    }
                    if (m.Text != null) xml.WriteString(m.Text);
                    xml.WriteEndElement();
                }
                xml.WriteEndElement();
            }
        }

        public static void Png(Artwork art, Stream output, int pixels)
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(Render(art, pixels)));
            encoder.Save(output);
        }

        public static BitmapSource Render(Artwork art, int pixels)
        {
            var drawing = new DrawingVisual();
            using (var dc = drawing.RenderOpen())
            {
                dc.PushTransform(new ScaleTransform(pixels / art.Width, pixels / art.Width));
                art.Draw(dc);
                dc.Pop();
            }
            return Raster(drawing, pixels, (int)Math.Round(pixels * art.Height / art.Width));
        }

        public static void WriteBitmap(Visual source, int width, int height, Stream output)
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(Raster(source, width, height)));
            encoder.Save(output);
        }

        static BitmapSource Raster(Visual source, int width, int height)
        {
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(source);
            return bitmap;
        }

        static string PdfColor(string hex)
        {
            var c = Palette.Rgb(hex);
            return N(c.R / 255.0) + " " + N(c.G / 255.0) + " " + N(c.B / 255.0);
        }

        static void Outline(StringBuilder commands, Mark m)
        {
            var text = m.Label();
            var glyphs = text.BuildGeometry(m.TopLeft(text)).GetFlattenedPathGeometry(.04, ToleranceType.Absolute);
            foreach (var contour in glyphs.Figures)
            {
                commands.AppendLine(Pair(contour.StartPoint) + " m");
                foreach (var segment in contour.Segments)
                {
                    var line = segment as LineSegment;
                    if (line != null) commands.AppendLine(Pair(line.Point) + " l");
                    else foreach (var pt in ((PolyLineSegment)segment).Points) commands.AppendLine(Pair(pt) + " l");
                }
                commands.AppendLine("h");
            }
        }

        static void Circle(StringBuilder commands, Point c, double r)
        {
            var u = new Vector(r, 0);
            commands.AppendLine(Pair(c + u) + " m");
            for (int i = 0; i < 4; i++)
            {
                var v = new Vector(-u.Y, u.X);
                commands.AppendLine(Pair(c + u + v * .55228475) + " " +
                    Pair(c + v + u * .55228475) + " " + Pair(c + v) + " c");
                u = v;
            }
            commands.AppendLine("h");
        }

        // A single page of vector paths. Glyph outlines avoid external font dependencies.
        public static void Pdf(Artwork art, Stream output, double mm)
        {
            double width = mm * 72 / 25.4, scale = width / art.Width;
            string height = N(scale * art.Height);
            var commands = new StringBuilder();
            commands.AppendLine(N(scale) + " 0 0 -" + N(scale) + " 0 " + height + " cm");
            commands.AppendLine("1 J 1 j");
            foreach (var m in art.Marks)
            {
                if (m.Fill != null) commands.AppendLine(PdfColor(m.Fill) + " rg");
                if (m.Stroke != null)
                {
                    commands.AppendLine(PdfColor(m.Stroke) + " RG " + N(m.Weight) + " w");
                    string dash = N(m.Weight * 4);
                    commands.AppendLine(m.Dashed ? "[" + dash + " " + dash + "] 0 d" : "[] 0 d");
                }
                if (m.Text != null) Outline(commands, m);
                else if (m.Radius > 0) Circle(commands, m.Points[0], m.Radius);
                else
                {
                    commands.AppendLine(Pair(m.Points[0]) + " m");
                    for (int i = 1; i < m.Points.Length; i++) commands.AppendLine(Pair(m.Points[i]) + " l");
                    if (m.Fill != null) commands.AppendLine("h");
                }
                commands.AppendLine(m.Fill == null ? "S" : m.Stroke == null ? "f*" : "B*");
            }
            // All serialized bytes are ASCII, so character offsets equal byte offsets.
            var pdf = new StringBuilder("%PDF-1.4\n");
            var offsets = new int[5];
            Action<int, string> obj = (id, body) => {
                offsets[id] = pdf.Length;
                pdf.Append(id).Append(" 0 obj\n").Append(body).Append("\nendobj\n");
            };
            obj(1, "<< /Type /Catalog /Pages 2 0 R >>");
            obj(2, "<< /Type /Pages /Count 1 /Kids [3 0 R] >>");
            obj(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 " + N(width) + " " + height + "] /Resources << >> /Contents 4 0 R >>");
            obj(4, "<< /Length " + commands.Length + " >>\nstream\n" + commands + "endstream");
            int start = pdf.Length;
            pdf.Append("xref\n0 5\n0000000000 65535 f \n");
            for (int i = 1; i <= 4; i++) pdf.Append(offsets[i].ToString("D10", Numbers.Invariant)).Append(" 00000 n \n");
            pdf.Append("trailer\n<< /Size 5 /Root 1 0 R >>\nstartxref\n").Append(start).Append("\n%%EOF\n");
            var bytes = Encoding.ASCII.GetBytes(pdf.ToString());
            output.Write(bytes, 0, bytes.Length);
        }
    }
}

using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using V = System.Windows.Media.Media3D.Vector3D;

namespace Bloch
{
    static partial class Tests
    {
        static partial void GraphicsChecks()
        {
            var f = Bloch.Example.Create();
            var p = new Palette(false);
            var sample = f.Active.Value(f.Time);
            foreach (var cam in new[] { Camera.Home, new Camera(0, 0, 1), new Camera(-2, Math.PI / 2, 1.6) })
            {
                f.View = cam;
                var art = Projection.Compose(f);
                var lens = new Projection(cam, p, art);
                var expected = lens.Project(sample);
                var trail = art.Marks.First(m => m.Stroke == p.Accent && m.Points.Length > 50);
                Check((trail.Points.Last() - expected).Length < 1e-9, "trail and arrow meet");
                Check(art.Marks.Any(m => m.Radius > 0 && m.Points[0] == expected), "tip at projected value");
                Check(f.Active.Value(f.Time) == sample, "camera independent");
            }
            f.View = Camera.Home;
            var page = Projection.Compose(f);
            var north = new Projection(f.View, p, page).Project(new V(0, 0, 1));
            Check(north.Y < Projection.Center.Y, "positive Z up");
            Project.WriteFile(Path.GetFullPath("out/example.svg"), s => Export.Svg(page, s, 88));
            var doc = XDocument.Load("out/example.svg");
            XNamespace svg = "http://www.w3.org/2000/svg";
            Check(doc.Root.Attribute("width").Value == "88mm" && doc.Descendants(svg + "text").Count() == 4, "editable SVG");
            Check(!doc.Descendants(svg + "image").Any() && doc.Descendants(svg + "path").Count() > 10, "vector paths");
            Project.WriteFile(Path.GetFullPath("out/example.pdf"), s => Export.Pdf(page, s, 88));
            string pdf = File.ReadAllText("out/example.pdf", Encoding.ASCII);
            var offset = int.Parse(pdf.Split(new[] { "startxref\n" }, StringSplitOptions.None).Last().Split('\n')[0]);
            Check(pdf.Substring(offset, 4) == "xref" && !pdf.Contains("/Image") && pdf.Contains(" c\r\n"), "vector PDF cross-reference and curves");
            Project.WriteFile(Path.GetFullPath("out/example.png"), s => Export.Png(page, s, 640));
            using (var png = new MemoryStream())
            {
                Export.Png(Projection.Compose(f, true), png, 300);
                png.Position = 0;
                var frame = BitmapFrame.Create(png);
                byte[] pixel = new byte[4];
                frame.CopyPixels(new Int32Rect(0, 0, 1, 1), pixel, 4, 0);
                Check(frame.PixelWidth == 300 && pixel[3] == 0, "transparent PNG");
            }
        }
    }
}

using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;

namespace Bloch
{
    static partial class Tests
    {
        static void PanelExports()
        {
            var f = Bloch.Example.Create();
            f.Plots.AddRange(new[] { Channel.X, Channel.Y, Channel.Z });
            var page = new ExportPage(f, false, true);
            Check(new ExportPage(f).Height == 640 && page.Height == 1013, "opt-in panel dimensions");
            Project.WriteFile(Path.GetFullPath("out/panels.svg"), s => Export.Svg(page, s, 88));
            var svg = XDocument.Load("out/panels.svg");
            XNamespace ns = "http://www.w3.org/2000/svg";
            var rows = svg.Root.Element(ns + "g");
            Check(rows.Attribute("id").Value == "plots" && !svg.Descendants(ns + "image").Any(), "vector plot group");
            Check(rows.Elements(ns + "text").Count(e => e.Value == "M") == 3 &&
                rows.Elements(ns + "path").Count(e => e.Attribute("stroke") != null &&
                e.Attribute("stroke").Value == new Palette(false).Accent) == 3, "editable components and traces");
            Check(svg.Root.Attribute("viewBox").Value == "0 0 640 1013", "SVG framing");
            Project.WriteFile(Path.GetFullPath("out/panels.pdf"), s => Export.Pdf(page, s, 88));
            string pdf = File.ReadAllText("out/panels.pdf");
            Check(pdf.Contains("1 0 0 1 0 640 cm") && !pdf.Contains("/Image"), "plots are PDF vectors");
            Project.WriteFile(Path.GetFullPath("out/panels.png"), s => Export.Png(page, s, 640));
            var alpha = Export.Render(new ExportPage(f, true, true), 640);
            var pixel = new byte[4];
            alpha.CopyPixels(new Int32Rect(1, 650, 1, 1), pixel, 4, 0);
            Check(alpha.PixelHeight == 1013 && pixel[3] == 0, "transparent plot background");

            var animation = new Animation(f, 640, new FramePlan(MovieFormat.Gif, 1, 5), false, true);
            Project.WriteFile(Path.GetFullPath("out/panels.gif"), s => animation.Write(s, i => { }));
            using (var file = File.OpenRead("out/panels.gif"))
            {
                var decoded = new GifBitmapDecoder(file, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                Check(decoded.Frames.Count == 5 && decoded.Frames.All(b => b.PixelHeight == 1013), "GIF includes all three panels");
                CheckCursor(decoded.Frames[1], .2);
                CheckCursor(decoded.Frames[4], .8);
            }
            using (var stream = new MemoryStream())
            {
                new Animation(f, 640, new FramePlan(MovieFormat.PngSequence, 1, 4), true, true).Write(stream, i => { });
                stream.Position = 0;
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Read))
                using (var frame = new MemoryStream())
                {
                    using (var entry = zip.Entries[2].Open()) entry.CopyTo(frame);
                    frame.Position = 0;
                    var png = BitmapFrame.Create(frame);
                    Check(png.PixelHeight == 1013, "ZIP frame includes panels");
                    CheckCursor(png, .5);
                }
            }
        }

        static void CheckCursor(BitmapSource source, double fraction)
        {
            // Check the actual encoded strip through the gaps between rows, clear of curves and axes.
            var picture = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
            int x = (int)Math.Round(96 + fraction * (640 - 96 - 40));
            foreach (int y in new[] { 752, 864 })
            {
                var pixels = new byte[20];
                picture.CopyPixels(new Int32Rect(x - 2, y, 5, 1), pixels, pixels.Length, 0);
                Check(Enumerable.Range(0, 5).Any(i => pixels[i * 4 + 2] < 155 && pixels[i * 4 + 3] > 100),
                    "exported playhead at " + fraction);
            }
        }
    }
}

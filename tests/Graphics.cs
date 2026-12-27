using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Media;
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
            var cache = new DrawingCache();
            var line = new Mark { Stroke = "#111111", Weight = 1 };
            var solid = cache.Stroke(line);
            Check(cache.Stroke(line) == solid && solid.IsFrozen, "reuse a frozen pen");
            line.Dashed = true;
            Check(cache.Stroke(line) != solid && cache.Stroke(line).DashStyle.Dashes.Count == 2, "keep dashed and solid strokes distinct");
            PreviewCheck(f.Copy());
            AngleChecks(f.Copy());
            PanelExports();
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
            var page = new ExportPage(f);
            var north = new Projection(f.View, p, page.Sphere).Project(new V(0, 0, 1));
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
                Export.Png(new ExportPage(f, true), png, 300);
                png.Position = 0;
                var frame = BitmapFrame.Create(png);
                byte[] pixel = new byte[4];
                frame.CopyPixels(new Int32Rect(0, 0, 1, 1), pixel, 4, 0);
                Check(frame.PixelWidth == 300 && pixel[3] == 0, "transparent PNG");
            }
            f.Orbit();
            var clip = new Animation(f, 240, new FramePlan(MovieFormat.Gif, f.PlaybackSeconds, 5), false);
            int count = 0;
            Project.WriteFile(Path.GetFullPath("out/example.gif"), s => clip.Write(s, n => count = n));
            using (var gif = File.OpenRead("out/example.gif"))
            {
                var decoder = new GifBitmapDecoder(gif, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                Check(count == 25 && decoder.Frames.Count == count, "GIF count");
                var metadata = (BitmapMetadata)decoder.Frames[12].Metadata;
                Check((ushort)metadata.GetQuery("/grctlext/Delay") == 20, "GIF timing");
                Check(decoder.Frames[14].PixelWidth == 240, "GIF frame width");
                var still = new PngBitmapEncoder();
                still.Frames.Add(decoder.Frames[14]);
                Project.WriteFile(Path.GetFullPath("out/gif-frame.png"), still.Save);
                var rgba = new FormatConvertedBitmap(decoder.Frames[14], System.Windows.Media.PixelFormats.Bgra32, null, 0);
                var flat = new byte[4 * 240];
                rgba.CopyPixels(new Int32Rect(0, 0, 240, 1), flat, flat.Length, 0);
                Check(Enumerable.Range(0, 240).All(i => flat[i * 4] == 244 && flat[i * 4 + 1] == 249 &&
                    flat[i * 4 + 2] == 250), "GIF preserves the paper color without dithering");
            }
            Near(f.Time, f.Start, "export leaves playhead intact");
            Invalid(() => new FramePlan(MovieFormat.Gif, 5, 51));
            f.Layers.Clear();
            f.Layers.Add(new Layer { Name = "Test", Data = Read("0,0,1\n0,0,-1", 15) });
            var longClip = new Animation(f, 128, new FramePlan(MovieFormat.PngSequence, 15, 60), true);
            Check(longClip.Count == 900, "15 s at 60 fps");
            Near(longClip.Time(42), .7, "sample boundary");
            Near(longClip.Time(899), 899.0 / 60, "right boundary excluded");
            using (var stream = new MemoryStream())
            {
                new Animation(f, 128, new FramePlan(MovieFormat.PngSequence, 1.5, 2), true).Write(stream, n => { });
                stream.Position = 0;
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Read))
                {
                    Check(zip.Entries.Count == 3 && zip.Entries.Last().FullName == "frame_000002.png", "numbered PNG archive");
                    using (var last = new MemoryStream())
                    {
                        using (var entry = zip.Entries.Last().Open()) entry.CopyTo(last);
                        last.Position = 0;
                        Check(BitmapFrame.Create(last).PixelWidth == 128, "decodable PNG frame");
                    }
                }
            }
            string path = Path.GetFullPath("out/cancel-test.tmp");
            File.WriteAllText(path, "intact");
            try { Project.WriteFile(path, output => clip.Write(output, n => { throw new OperationCanceledException(); })); }
            catch (OperationCanceledException) { }
            Check(File.ReadAllText(path) == "intact", "cancel preserves previous output");
        }

        static void PreviewCheck(Figure f)
        {
            var preview = new SpherePreview(f);
            foreach (var frame in new[] { 0.0, 255.5, 256.0, 256.5, 511.5, 512.0, 512.5, 600.0, 210.0 })
            {
                f.Seek(frame / 60.0);
                var visual = new DrawingVisual();
                using (var dc = visual.RenderOpen()) preview.Draw(dc);
                var actual = new RenderTargetBitmap(640, 640, 96, 96, PixelFormats.Pbgra32);
                actual.Render(visual);
                var expected = Export.Render(new ExportPage(f), 640);
                var a = new int[640 * 640];
                var b = new int[a.Length];
                actual.CopyPixels(a, 640 * 4, 0);
                expected.CopyPixels(b, 640 * 4, 0);
                // A rounded join split between two commands can change antialiasing at the seam.
                int different = 0;
                for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) different++;
                Check(different < 32, "preview and export agree at sample " + frame + " (" + different + " pixels)");
            }
        }
    }
}

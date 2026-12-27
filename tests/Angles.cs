using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Xml.Linq;
using V = System.Windows.Media.Media3D.Vector3D;

namespace Bloch
{
    static partial class Tests
    {
        static string AngleText(Figure f)
        {
            return string.Join(" ", Projection.Compose(f).Marks.Where(m =>
                m.Text != null && m.Text.EndsWith("°")).Select(m => m.Text));
        }

        static void AngleChecks(Figure f)
        {
            var north = new PolarAngles(new V(0, 0, 2));
            Near(north.Theta, 0, "north polar angle");
            Check(double.IsNaN(north.Phi), "no azimuth at pole");
            Near(new PolarAngles(new V(0, 0, -.5)).Theta, Math.PI, "south polar angle");
            var zero = new PolarAngles(new V());
            Check(double.IsNaN(zero.Theta) && double.IsNaN(zero.Phi), "undefined angles at origin");
            Near(new PolarAngles(new V(1, 0, 0)).Phi, 0, "+X azimuth");
            Near(new PolarAngles(new V(0, 1, 0)).Phi, Math.PI / 2, "+Y azimuth");
            Near(new PolarAngles(new V(0, -1, 0)).Phi, 1.5 * Math.PI, "-Y azimuth");
            var diagonal = new PolarAngles(new V(-1e-20, 1e-20, Math.Sqrt(2) * 1e-20));
            Near(diagonal.Theta, Math.PI / 4, "non-unit polar angle");
            Near(diagonal.Phi, .75 * Math.PI, "azimuth quadrant");
            Check(AngleText(f) == "", "clean default figure");
            f.Angles = true;
            Check(AngleText(f) == "122.4° 108.1°", "only numbers and degrees at the arcs");
            CheckArcLabels(f);
            var text = AngleText(f);
            f.Selected = 1;
            Check(AngleText(f) != text, "follow selected point layer");
            f.Active.Visible = false;
            Check(AngleText(f) == "", "hide annotation on invisible layer");
            f.Active.Visible = true;
            f.Selected = 0;
            f.Seek(f.End);
            Check(AngleText(f) == "180.0°", "south pole residual");
            f.Seek(f.Start);
            Check(AngleText(f) == "0.0°", "north pole readout");
            PreviewCheck(f.Copy());
            AngleExportChecks();
            AnglePlotChecks();
            AngleLayoutChecks(f.Copy());
            AngleSamples(f);
        }

        static void AngleExportChecks()
        {
            var scene = new Figure { Angles = true, Time = 2 };
            scene.Layers.Add(new Layer { Name = "Offset", Offset = 2, Sampling = Sampling.Hold,
                Data = Read("t,x,y,z\n0,1,0,0\n1,0,1,1\n2,0,0,0") });
            var clip = new Animation(scene, 320, new FramePlan(MovieFormat.Mp4, 1, 4), false);
            Check(AngleText(clip.Sample(0)) == "90.0° 0.0°", "first frame uses actual data");
            var frame = clip.Sample(1);
            const string expected = "54.7° 45.0°";
            Check(AngleText(frame) == expected, "angles from interpolated XYZ");
            frame.View = new Camera(2, -.42, 1.75);
            frame.Active.Scale = .3;
            frame.Projection = true;
            frame.Axes = false;
            Check(AngleText(frame) == expected, "angles independent of view, scale and XY projection");
            using (var svg = new MemoryStream())
            {
                Export.Svg(new ExportPage(frame, true), svg, 88);
                svg.Position = 0;
                XNamespace ns = "http://www.w3.org/2000/svg";
                Check(string.Join(" ", XDocument.Load(svg).Descendants(ns + "text").Select(x => x.Value)) == expected,
                    "editable angle labels in transparent SVG");
            }
            scene.Seek(2.5);
            Check(AngleText(scene) == "90.0° 0.0°", "held samples keep their angles");
            scene.Seek(4);
            Check(AngleText(scene) == "", "zero vector has no angles");
        }

        static void CheckArcLabels(Figure f)
        {
            var palette = new Palette(f.Dark);
            var art = Projection.Compose(f);
            var projection = new Projection(f.View, palette, art);
            var a = new PolarAngles(f.Active.Value(f.Time));
            var radial = new V(Math.Cos(a.Phi), Math.Sin(a.Phi), 0);
            var theta = projection.Project(.30 * (new V(0, 0, Math.Cos(a.Theta / 2)) + radial * Math.Sin(a.Theta / 2)));
            var phi = projection.Project(.45 * new V(Math.Cos(a.Phi / 2), Math.Sin(a.Phi / 2), 0));
            Check(art.Marks.Any(m => m.Text == "122.4°" && m.Fill == palette.Colors[1] &&
                (theta - m.Points[0]).Length < 1e-8), "polar label on the amber arc");
            Check(art.Marks.Any(m => m.Text == "108.1°" && m.Fill == palette.Colors[3] &&
                (phi - m.Points[0]).Length < 1e-8), "azimuth label on the teal arc");
        }

        static void AngleLayoutChecks(Figure f)
        {
            foreach (double zoom in new[] { .25, 1.0, 2.0, 8.0 })
            {
                Check(Enumerable.Range(0, 101).All(i => {
                    f.Seek(i * .1);
                    f.View = new Camera(i * Math.PI / 25, Math.PI * (i - 50) / 100, zoom);
                    var art = Projection.Compose(f);
                    var tags = art.Marks.Where(m => m.Text != null && m.Text.EndsWith("°")).ToArray();
                    int count = i == 0 || i == 100 ? 1 : 2;
                    return tags.Length == count && tags.All(tag => (tag.Points[0] - Projection.Center).Length < 125)
                        && (count == 1 || Math.Abs(tags[1].Points[0].X - tags[0].Points[0].X) >= 59 ||
                            Math.Abs(tags[1].Points[0].Y - tags[0].Points[0].Y) >= 23.99);
                }), "angle labels fit through camera orbit at zoom " + zoom);
            }
        }

        static void AngleSamples(Figure f)
        {
            f.Seek(6.8);
            var page = new ExportPage(f);
            Project.WriteFile(Path.GetFullPath("out/angles.pdf"), s => Export.Pdf(page, s, 88));
            Project.WriteFile(Path.GetFullPath("out/angles.svg"), s => Export.Svg(page, s, 88));
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                int index = 0;
                foreach (double t in new[] {0, .1, .8, 1.4, 2.2, 3.2, 3.7, 4.2, 5, 5.6, 6.8, 7.4, 8, 8.7, 9.4, 10})
                {
                    f.Seek(t);
                    dc.PushTransform(new TranslateTransform((index % 4) * 360, (index / 4) * 360));
                    dc.PushTransform(new ScaleTransform(360.0 / 640, 360.0 / 640));
                    new ExportPage(f).Draw(dc);
                    dc.Pop();
                    dc.Pop();
                    index++;
                }
            }
            Project.WriteFile(Path.GetFullPath("out/angle-samples.png"), s => Export.WriteBitmap(visual, 1440, 1440, s));
        }
    }
}

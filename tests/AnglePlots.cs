using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Xml.Linq;

namespace Bloch
{
    static partial class Tests
    {
        static void AnglePlotChecks()
        {
            var f = new Figure { Time = 3 };
            var layer = new Layer { Name = "Spin", Data = Read("0,1,0,0\n2,0,1,1"), Offset = 2,
                Sampling = Sampling.Linear, Stroke = Stroke.Dashed };
            f.Layers.Add(layer);
            f.Plots.AddRange(new[] { Channel.Theta, Channel.Phi });
            var ink = new Palette(false);
            var plot = new PlotLayout(f, 508, 220);
            var labels = plot.Chart.Marks.Where(m => m.Text != null).ToList();
            Check(labels.Any(m => m.Text == "θ" && m.Fill == ink.Polar) &&
                labels.Any(m => m.Text == "φ" && m.Fill == ink.Azimuth) &&
                labels.Count(m => m.Text == "180°") == 2 && labels.Any(m => m.Text == "360°"),
                "color-matched angle axes in degrees");
            Check(!f.Angles && !labels.Any(m => m.Text.Contains("compare")), "one layer without sphere angles");
            var cursors = plot.Cursor(3, false).Marks.Where(m => m.Radius > 0 && m.Stroke == ink.Accent).ToArray();
            Check(cursors.Length == 2 && cursors.All(m => m.Points[0].X == plot.X(3)), "shared angle playhead with offset");
            Near(cursors[0].Points[0].Y, 90 - 80 * 54.73561031724535 / 180, "midpoint polar angle from XYZ");
            Near(cursors[1].Points[0].Y, 190 - 80 * 45.0 / 360, "midpoint azimuth from XYZ");
            var paths = plot.Chart.Marks.Where(m => m.Dashed).ToArray();
            Check(paths.Length == 2 && cursors.All(m => paths.Any(p => p.Points.Contains(m.Points[0]))),
                "sparse XYZ samples refined through both markers");

            layer.Sampling = Sampling.Hold;
            plot = new PlotLayout(f, 508, 220);
            Check(plot.Chart.Marks.Where(m => m.Dashed).All(m => m.Points.Length == 3 &&
                m.Points[0].Y == m.Points[1].Y && m.Points[1].X == plot.X(4)), "held angle steps");
            layer.Data = Read("0,1,0,0\n1,0,0,1\n2,0,0,0");
            plot = new PlotLayout(f, 508, 220);
            paths = plot.Chart.Marks.Where(m => m.Dashed).ToArray();
            Check(paths.Length == 2 && paths[0].Points.Last().X == plot.X(4) && paths[1].Points.Last().X == plot.X(3),
                "hold each angle up to its first undefined sample");
            layer.Stroke = Stroke.Points;
            plot = new PlotLayout(f, 508, 220);
            Check(plot.Chart.Marks.Count(m => m.Fill == ink.Accent && m.Radius > 0) == 3, "only defined measured points");
            Check(plot.Cursor(3, false).Marks.Count(m => m.Stroke == ink.Accent) == 1 &&
                plot.Cursor(4, false).Marks.All(m => m.Stroke != ink.Accent), "no undefined markers at pole or zero");

            layer.Sampling = Sampling.Linear;
            layer.Stroke = Stroke.Dashed;
            f.Plots.Clear();
            f.Plots.Add(Channel.Phi);
            foreach (int sign in new[] { 1, -1 })
            {
                layer.Data = Read("0,1," + sign + ",0\n2,1," + (-sign) + ",0");
                plot = new PlotLayout(f, 508, 120);
                paths = plot.Chart.Marks.Where(m => m.Dashed).ToArray();
                Check(paths.Length == 2 && paths[0].Points.Last().X == plot.X(3) &&
                    paths[1].Points.First().X == plot.X(3) && paths.All(m =>
                        m.Points.Max(p => p.Y) - m.Points.Min(p => p.Y) <= 10.01),
                    "azimuth splits at +X without a false sweep");
            }

            // Neither singularity falls on the regular subdivision grid.
            foreach (var channel in new[] { Channel.Phi, Channel.Theta })
            {
                f.Plots[0] = channel;
                layer.Data = channel == Channel.Phi ? Read("0,1,2,1\n2,-.3,-.6,1") : Read("0,1,2,3\n2,-.3,-.6,-.9");
                plot = new PlotLayout(f, 508, 120);
                paths = plot.Chart.Marks.Where(m => m.Dashed).ToArray();
                Check(paths.Length == 2 && paths.All(m => m.Points.All(p => p.Y == m.Points[0].Y)),
                    "break at an interpolated singularity for " + channel);
                Near((paths[0].Points.Last().X + paths[1].Points.First().X) / 2, plot.X(2 + 2 / 1.3),
                    "center the gap on the singularity for " + channel);
            }

            f = Bloch.Example.Create();
            f.Angles = true;
            f.Plots.AddRange(new[] { Channel.Theta, Channel.Phi });
            var page = new ExportPage(f, false, true);
            Check(new ExportPage(f).Height == 640 && page.Height == 901, "optional angle panels in exports");
            Project.WriteFile(Path.GetFullPath("out/angle-plots.pdf"), s => Export.Pdf(page, s, 88));
            Project.WriteFile(Path.GetFullPath("out/angle-plots.svg"), s => Export.Svg(page, s, 88));
            XNamespace ns = "http://www.w3.org/2000/svg";
            var svg = XDocument.Load("out/angle-plots.svg");
            var text = svg.Root.Element(ns + "g").Elements(ns + "text").Select(m => m.Value).ToList();
            Check(text.Contains("θ") && text.Contains("φ") && text.Contains("360°") &&
                !svg.Descendants(ns + "image").Any(), "editable vector angle plots");
        }
    }
}

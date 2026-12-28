using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using V = System.Windows.Media.Media3D.Vector3D;

namespace Bloch
{
    static class Response
    {
        public static readonly string[] Labels = { "Mz", "Mx", "My", "Transverse magnitude" };

        static void Fill(Artwork art, double x, double y, double w, double h, string color)
        {
            art.Path(new[] { new Point(x,y), new Point(x+w,y), new Point(x+w,y+h), new Point(x,y+h) },
                null, 0, false, color);
        }

        public static Artwork Plot(SpinRun run, Palette p, int metric, bool gain, ReferenceFrame frame = default(ReferenceFrame))
        {
            var a = new Artwork(640, 388);
            Fill(a, 0, 0, a.Width, a.Height, p.Paper);
            var s = run.Sequence;
            bool grid = s.Sweep == Sweep.Grid;
            gain = grid || gain;
            double peak = s.Initial.Length == 0 ? 1 : s.Initial.Length;
            double low = metric == 3 ? 0 : -peak;
            Func<V,double> y = v => metric == 0 ? v.Z : metric == 1 ? v.X : metric == 2 ? v.Y :
                Math.Sqrt(v.X*v.X + v.Y*v.Y);
            Func<V,double> x = m => gain ? m.X : m.Y;
            double xmin = run.Members.Min(x), xmax = run.Members.Max(x);
            double ymin = grid ? s.MinOffset : low, ymax = grid ? s.MaxOffset : peak;
            const double left = 90, top = 61, height = 254;
            double width = grid ? 444 : 494;
            string label = "Final " + Labels[metric] + (frame.Lab ? " · lab" : "");
            a.Text(new Point(320, 21), grid ? label + "    ·    Offset (rad/s) vs RF gain" : label, 21, p.Ink);
            a.Text(new Point(left + width / 2, 365), gain ? "RF gain" : "Additional offset (rad/s)", 17, p.Ink);
            int n = s.Count;
            int divisions = grid ? Math.Min(4, n - 1) : 4;
            for (int i = 0; i <= divisions; i++)
            {
                double u = (double)i / divisions;
                double pos = grid ? (.5 + u * (n - 1)) / n : u;
                double xx = left + width * pos, yy = top + height * (1 - pos);
                if (!grid)
                {
                    a.Line(new Point(left, yy), new Point(left + width, yy), p.Rule, .9);
                    a.Line(new Point(xx, top), new Point(xx, top + height), p.Rule, .9);
                }
                if (xmin != xmax || i == divisions / 2)
                    a.Text(new Point(xx, 333), Numbers.Short(xmin + u * (xmax - xmin)), 14, p.Muted);
                if (ymin != ymax || i == divisions / 2)
                    a.Text(new Point(46, yy), Numbers.Short(ymin + u * (ymax - ymin)), 14, p.Muted);
            }
            if (grid)
            {
                for (int j = 0; j < run.Members.Length; j++)
                {
                    double fraction = (y(frame.At(run.Final(j), run.Mean.End)) - low) / (peak - low);
                    Fill(a, left + (j % n) * width / n, top + (n - 1 - j / n) * height / n,
                        width / n + .2, height / n + .2, p.Ramp(fraction));
                }
                for (int i = 0; i < 65; i++)
                    Fill(a, 562, top + height * (64-i)/65, 13, height/65 + .3, p.Ramp(i/64.0));
                for (int i = 0; i <= 2; i++)
                    a.Text(new Point(606, top + height * (1 - i*.5)), Numbers.Short(low + (peak-low)*i*.5), 13, p.Ink);
            }
            else
            {
                var pts = new Point[run.Members.Length];
                for (int i = 0; i < pts.Length; ++i)
                {
                    double t = xmin == xmax ? .5 : (x(run.Members[i]) - xmin) / (xmax - xmin);
                    pts[i] = new Point(left + width*t, top + height * (peak - y(frame.At(run.Final(i), run.Mean.End))) / (peak-low));
                }
                if (s.Sweep != Sweep.Custom && s.Sweep != Sweep.Paired) a.Path(pts, p.Accent, 2);
                foreach (Point pt in pts) a.Circle(pt, pts.Length > 120 ? 1.7 : 3, p.Accent);
            }
            return a;
        }
    }

    sealed partial class Editor
    {
        void ShowResponse()
        {
            var run = Scene.Active.Run;
            int metric = 0, format = 0;
            bool gain = Current.Sweep == Sweep.Rabi;
            var form = new Form(window, Root, "Final response", "Save…", 706);
            var view = new Image { Width = 640, Height = 388, Margin = new Thickness(0,8,0,12) };
            Artwork chart = null;
            Action update = () => {
                chart = Response.Plot(run, palette, metric, gain, Scene.Frame);
                view.Source = new DrawingImage(chart.Drawing());
            };
            form.Choice("Show", Response.Labels, metric, i => { metric = i; update(); });
            if (Current.Sweep == Sweep.Custom || Current.Sweep == Sweep.Paired)
                form.Choice("Horizontal", new[] { "Offset", "RF gain" }, 0, i => { gain = i == 1; update(); });
            form.Add(view);
            var detail = new TextBlock { FontSize=14, Text=PulsePlot.Description(run,0,Scene.Frame) };
            form.Add(detail);
            view.MouseMove += (sender,e)=>{
                Point p=e.GetPosition(view);
                int i=0;
                if (run.Sequence.Sweep==Sweep.Grid)
                {
                    int n=run.Sequence.Count;
                    int x=(int)Numbers.Clamp((p.X-90)*n/444,0,n-1);
                    int y=(int)Numbers.Clamp((315-p.Y)*n/254,0,n-1);
                    i=y*n+x;
                }
                else
                {
                    double closest=double.PositiveInfinity;
                    int j=0;
                    foreach (var dot in chart.Marks.Where(m=>m.Radius>0))
                    {
                        double distance=(dot.Points[0]-p).LengthSquared;
                        if (distance<closest) { closest=distance; i=j; }
                        j++;
                    }
                }
                detail.Text=PulsePlot.Description(run,i,Scene.Frame);
            };
            form.Choice("Format", new[] { "SVG · 140 mm", "PDF · 140 mm", "PNG · 1920 px", "CSV · all final states" },
                format, i => format = i);
            update();
            if (!form.Accept(() => { })) return;
            if (format == 3) { ExportData(3); return; }
            string ext = new[] { "svg", "pdf", "png" }[format];
            var save = new SaveFileDialog { DefaultExt = "." + ext, Filter = "Response|*." + ext,
                FileName = "Response." + ext, OverwritePrompt = true };
            if (save.ShowDialog(window) != true) return;
            var page = new ExportPage(Scene, chart);
            Project.WriteFile(save.FileName, output => {
                if (format == 0) Export.Svg(page, output, 140);
                else if (format == 1) Export.Pdf(page, output, 140);
                else Export.Png(page, output, 1920);
            });
        }
    }
}

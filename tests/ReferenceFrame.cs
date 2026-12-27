using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media.Imaging;
using V = System.Windows.Media.Media3D.Vector3D;

namespace Bloch
{
    static partial class Tests
    {
        static Figure LabExample()
        {
            var f = new Figure { Frame = new ReferenceFrame(true, 3000), RunSeconds = 5, Time = .00062, Angles = true };
            var layer = new Layer { Name = "X inversion", Trail = Trail.Entire, PinFinal = true };
            layer.SetRun(new SpinRun(Sequence.Example(1)));
            f.Layers.Add(layer);
            f.Plots.AddRange(new[] { Channel.X, Channel.Y, Channel.Z });
            return f;
        }

        static void ReferenceFrameChecks()
        {
            var x = new V(1, 0, 0);
            var y = new V(0, 1, 0);
            var lab = new ReferenceFrame(true, 1);
            Near((lab.At(x, .25) + y).Length, 0, "lab quarter turn toward -Y");
            Near((lab.At(y, .25) - x).Length, 0, "lab Y rotates toward X");
            Near((lab.At(x, -.25) - y).Length, 0, "negative timestamp");
            Near((new ReferenceFrame(true, -1).At(x, .25) - y).Length, 0, "signed frequency");
            Check(new ReferenceFrame(false, 1).At(x, .25) == x && new ReferenceFrame(true, 0).At(x, .25) == x,
                "zero frequency and rotating view agree");
            Invalid(() => new ReferenceFrame(true, double.NaN));

            var f = new Figure { Frame = lab, Time = 2.25, Angles = true };
            var l = new Layer { Name = "Transverse", Sampling = Sampling.Linear, Offset = 2,
                Data = Read("t,x,y,z\n0,1,0,0\n1,1,0,0") };
            f.Layers.Add(l);
            Near((lab.Value(l, f.Time) + y).Length, 0, "source time independent of layer shift");
            Check(AngleText(f) == "90.0° 270.0°", "lab angular annotations");
            var path = l.Path(lab);
            Check(path.Count == 65 && path.At(0) == x && path.At(64) == x && path.At(16).Y == -1,
                "full turn resolved between two identical endpoints");
            Check(path == l.Path(lab) && l.Data.Count == 2 && l.Path(new ReferenceFrame(false, 1)) == l.Data,
                "reusable display grid preserves source samples");
            l.Stroke = Stroke.Points;
            Check(l.Path(lab).Count == 2, "measurements stay discrete");
            l.Stroke = Stroke.Solid;
            l.Sampling = Sampling.Hold;
            Check(lab.Value(l, f.Time) == x && l.Path(lab).Count == 2, "hold measured vector at acquisition time");
            var animated = new Animation(f, 320, new FramePlan(MovieFormat.PngSequence, 2, 8), true);
            Check(AngleText(animated.Sample(4)) == "90.0° 270.0°" && AngleText(f) == "90.0° 0.0°",
                "movie interpolates underlying trajectory before rotating");
            l.Sampling = Sampling.Linear;
            var tooDense = f.Copy();
            tooDense.Frame = new ReferenceFrame(true, 1e8);
            Invalid(tooDense.Validate);
            tooDense.Active.Trail = Trail.None;
            tooDense.Validate();
            Check((tooDense.Frame.Value(tooDense.Active, 2.0000000025) + y).Length < 1e-6, "100 MHz vector-only display");
            tooDense.Plots.Add(Channel.Y);
            Invalid(tooDense.Validate);
            var dense = l.Path(new ReferenceFrame(true, 1000));
            Check(dense.Count == 64001 && dense.At(16).Y == -1 && dense.At(64000) == x, "one thousand complete lab turns");
            f.Plots.AddRange(new[] { Channel.X, Channel.Y, Channel.Phi });
            var graph = new PlotLayout(f, 640, 320);
            var cursors = graph.Cursor(f.Time, false).Marks.Where(m => m.Radius == 3.7).ToArray();
            Near(cursors[0].Points[0].Y, 50, "lab X cursor");
            Near(cursors[1].Points[0].Y, 190, "lab Y cursor");
            Near(cursors[2].Points[0].Y, 230, "lab azimuth cursor");
            var trace = graph.Chart.Marks.First(m => m.Weight == 1.8);
            Near(trace.Points[16].Y, 50, "lab curve meets cursor");
            Check(trace.Points.Length == 65, "lab plot resolves the turn");

            var s = Sequence.Example(0);
            s.Initial = x;
            s.Sweep = Sweep.Custom;
            s.Custom = new[] { new V(1,0,3), new V(.75,500*Math.PI,1) };
            var run = new SpinRun(s);
            l.SetRun(run);
            l.PinFinal = true;
            l.Members = SpinStyle.Tips;
            l.Offset = 0;
            f.Frame = lab = new ReferenceFrame(true, 250);
            f.Seek(.0005);
            var drawing = Projection.Compose(f);
            var lens = new Projection(f.View, new Palette(f), drawing);
            var tips = drawing.Marks.Where(m => m.Radius == 3.5).ToArray();
            Near((tips[0].Points[0] - lens.Project(new V(Math.Sqrt(.5),-Math.Sqrt(.5),0))).Length, 0,
                "individual nominal spin rotates");
            Near((tips[1].Points[0] - lens.Project(-y)).Length, 0, "member detuning counted once");
            var expected = -.25*x - .75*y;
            Near((lab.Value(l, l.End) - expected).Length, 0, "rotated weighted mean");
            Near((drawing.Marks.Single(m => m.Radius == 7).Points[0] - lens.Project(expected)).Length, 0, "lab final pin");
            var final = Editor.DataCsv(run, 3, lab).Trim().Split('\n');
            Near(Numbers.Read(final[1].Split(',')[4], "My"), -1, "final states CSV rotates every member");
            var mean = Read(Editor.DataCsv(run, 2, lab));
            Near((mean.At(mean.Count - 1) - expected).Length, 0, "mean CSV agrees with lab pin");
            var response = Response.Plot(run, new Palette(f), 2, true, lab);
            Near(response.Marks.First(m => m.Radius == 3).Points[0].Y, 315, "lab response follows My");
            Check(Editor.DataCsv(run, 0, lab) == Editor.DataCsv(run, 0), "raw controls unchanged");

            var drive = new Sequence { Normalized = false, Input = Read("0,1,0,2\n1,0,0,0") };
            var rotating = new SpinRun(drive);
            f.Frame = new ReferenceFrame(true, 1);
            var field = ReadControls(Editor.DataCsv(rotating, 1, f.Frame));
            Near(field.At(16).Y, -1, "rotating transverse drive in lab CSV");
            Near(field.At(16).Z, 2 + 2*Math.PI, "lab longitudinal bias");
            l.SetRun(rotating);
            f.Plots.Clear();
            f.Plots.Add(Channel.By);
            var line = new PlotLayout(f, 640, 120);
            Near(line.Cursor(.25, false).Marks.Single(m => m.Radius == 3.7).Points[0].Y, 90, "lab field cursor");
            Near(line.Chart.Marks.First(m => m.Weight == 1.8).Points[16].Y, 90, "held input rotates continuously");

            var sample = LabExample();
            var layer = sample.Active;
            Near((sample.Frame.Value(layer, .0005) + y).Length, 0, "lab inversion halfway");
            Near((layer.Run.Value(.0005) - y).Length, 0, "rotating frame unchanged");
            var shot = new Animation(sample, 640, new FramePlan(MovieFormat.Mp4, 1.25, 7), false);
            var fractional = shot.Sample(4);
            Near((fractional.Frame.Value(fractional.Active, fractional.Time) -
                sample.Frame.At(layer.Run.Value(shot.Time(4)), shot.Time(4))).Length, 0, "fractional frame uses physical clock");
            Project.WriteFile(Path.GetFullPath("out/Lab-frame.bloch"), stream => Project.Save(sample, stream));
            using (var file = File.OpenRead("out/Lab-frame.bloch"))
            {
                var restored = Project.Load(file);
                Check(restored.Frame.Lab && restored.Frame.Hz == 3000 && !restored.Active.Run.Sequence.PositiveHamiltonian,
                    "portable lab view and new Hamiltonian");
                Near((restored.Frame.Value(restored.Active, restored.Time) - sample.Frame.Value(layer, sample.Time)).Length,
                    0, "restored physical motion");
            }
            var page = new ExportPage(sample, false, true);
            Project.WriteFile(Path.GetFullPath("out/lab.png"), output => Export.Png(page, output, 640));
            Project.WriteFile(Path.GetFullPath("out/lab.pdf"), output => Export.Pdf(page, output, 88));
            Project.WriteFile(Path.GetFullPath("out/lab.svg"), output => Export.Svg(page, output, 88));
            Project.WriteFile(Path.GetFullPath("out/lab.gif"), output =>
                new Animation(sample, 400, new FramePlan(MovieFormat.Gif, 2, 25), false, true).Write(output, i => { }));
            using (var file = File.OpenRead("out/lab.gif"))
                Check(new GifBitmapDecoder(file, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames.Count == 50,
                    "lab GIF with plots");
        }
    }
}

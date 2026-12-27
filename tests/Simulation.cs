using System;
using System.IO;
using System.Linq;
using V = System.Windows.Media.Media3D.Vector3D;

namespace Bloch
{
    static partial class Tests
    {
        static void SimulationChecks()
        {
            var s = Sequence.Example(1);
            var r = new SpinRun(s);
            Near(r.Value(.0005).Y, -1, "positive X sends Z to minus Y");
            Near(r.Value(.001).Z, -1, "pi inversion");
            Near(r.Value(.0004321).Length, 1, "exact intermediate rotation");
            var absolute = s.Copy();
            absolute.ConvertUnits(false);
            Near((new SpinRun(absolute).Value(.0004123) - r.Value(.0004123)).Length, 0, "calibration");
            absolute.ConvertUnits(true);
            Near(absolute.Input.At(170).X, 1, "normalized roundtrip");
            var edited = s.Copy();
            edited.Input = new Track(Enumerable.Range(0,401).Select(s.Input.Time),
                Enumerable.Range(0,401).Select(i => i == 220 ? new V() : s.Input.At(i)));
            var partial = new SpinRun(edited, r);
            Check(partial.Reused == 220, "reuse unchanged prefix");
            Near((partial.Final(0) - new SpinRun(edited).Final(0)).Length, 0, "recompute suffix");
            var ramp = new Sequence { Mode = Sampling.Linear, Normalized = false, Initial = new V(.5, 0, 0),
                Input = Read("0,0,0,0\n.25,0,0,0\n1,0,0," + Numbers.Exact(Math.PI / .75)) };
            Near(new SpinRun(ramp).Final(0).Y, .5, "linear field area and initial length");
            double elapsed = .5137 - .25;
            Near(new SpinRun(ramp).Value(.5137).Y, .5 * Math.Sin(Math.PI / 2 * elapsed * elapsed / (.75 * .75)),
                "partial interval uses midpoint of partial linear field");
            var draw = new WaveStroke(ramp.Input, 1, PenTool.Line, 0, -1);
            draw.Move(2, 1);
            Near(draw.At(1).Y, -.5, "line on an irregular grid");
            draw.Move(1, 1);
            Near(draw.At(2).Y, 0, "line preview restores earlier samples");
            var pulse = new WaveStroke(ramp.Input, 2, PenTool.Pulse, 2, 1);
            pulse.Move(0, 0);
            Near(pulse.At(0).Z, 1, "reverse pulse height");
            Near(pulse.At(2).Z, ramp.Input.At(2).Z, "pulse excludes right edge");
            var single = new WaveStroke(ramp.Input, 0, PenTool.Point, 1, .4);
            single.Move(2, .6);
            Check(single.At(1).X == .6 && single.At(2).X == 0, "point edits only the anchor");
            Check(WaveStroke.Resize(s, .0003, 33, true).Count == 33, "resample");
            Near(WaveStroke.Process(s.Input, 0, true).At(100).X, .75, "smooth selected row");
            Near(Editor.ParseRate("2*pi*1000","rate"), s.XY, "rate input");
            var inputs = Read(Editor.DataCsv(r, 0));
            Near(inputs.At(150).X, 1, "normalized control CSV");
            Near(Read(Editor.DataCsv(r, 1)).At(150).X, s.XY, "absolute control CSV");
            Near(Read(Editor.DataCsv(r, 2)).At(r.Mean.Count-1).Z, -1, "magnetization CSV");
            var ensemble = Sequence.Example(3);
            var refocused = new SpinRun(ensemble);
            Check(refocused.Value(.000475).Length < .3 && refocused.Mean.At(refocused.Mean.Count-1).Length > .97,
                "finite pi pulse refocuses an offset ensemble");
            Check(new SpinRun(ensemble, null, true).Members.Length < refocused.Members.Length, "reduced live preview");
            ensemble.Sweep = Sweep.Grid;
            ensemble.Count = 5;
            ensemble.Gaussian = true;
            var grid = new SpinRun(ensemble);
            var figure = new Figure();
            var heat = new ExportPage(figure, Response.Plot(grid, new Palette(figure), 0, false));
            Check(heat.Sphere.Marks.Count(m => m.Fill != null && m.Points.Length == 4) == 91, "heatmap cells and scale");
            var study = Sequence.Example(1);
            study.Sweep = Sweep.Grid;
            study.MinGain = .4;
            study.MaxGain = 1.6;
            study.Count = 31;
            var response = new ExportPage(figure, Response.Plot(new SpinRun(study), new Palette(figure), 0, false));
            Project.WriteFile(Path.GetFullPath("out/response.png"), stream => Export.Png(response, stream, 960));
            Project.WriteFile(Path.GetFullPath("out/response.svg"), stream => Export.Svg(response, stream, 140));
            Project.WriteFile(Path.GetFullPath("out/response.pdf"), stream => Export.Pdf(response, stream, 140));
            var profile = new ExportPage(figure, Response.Plot(refocused, new Palette(figure), 1, false));
            Project.WriteFile(Path.GetFullPath("out/response-line.png"), stream => Export.Png(profile, stream, 640));
            Check(grid.Members.Length == 25 && grid.Members[12].Z > grid.Members[0].Z, "Gaussian product grid");
            var fan = new Figure { Time = .00039, RunSeconds = 5 };
            var memberLayer = new Layer { Name = "Spin echo" };
            memberLayer.SetRun(refocused);
            fan.Layers.Add(memberLayer);
            Check(Projection.Compose(fan).Marks.Count(m => m.Weight == 1.15) == 41, "fan of arrows");
            memberLayer.Members = SpinStyle.Tips;
            Check(Projection.Compose(fan).Marks.Count(m => m.Radius == 3.5) == 41, "tip cloud");
            memberLayer.Members = SpinStyle.Mean;
            Check(!Projection.Compose(fan).Marks.Any(m => m.Radius == 3.5), "mean only");
            var clip = new Animation(fan, 640, new FramePlan(MovieFormat.Mp4, 2, 60), false);
            Near(clip.Sample(60).Time, .0005, "simulation clock independent of runtime");
            Near((clip.Sample(44).Active.Value(clip.Time(44)) - refocused.Value(clip.Time(44))).Length, 0, "export samples the run");
            s.Sweep = Sweep.Custom;
            s.Custom = Editor.ReadMembers(new StringReader("gain,offset,weight\n0,0,3\n1,0,1"));
            var layer = new Layer { Name = "Ensemble", Members = SpinStyle.Tips, Gradient = Gradient.Amplitude };
            layer.SetRun(new SpinRun(s));
            Near(layer.Value(.001).Z, .5, "weighted mean");
            var f = new Figure { Time = .00036, RunSeconds = 5 };
            f.Layers.Add(layer);
            f.Layers.Add(Example().Active);
            using (var stream = new MemoryStream())
            {
                Project.Save(f, stream);
                stream.Position = 0;
                var loaded = Project.Load(stream);
                Check(loaded.Active.Run.Members.SequenceEqual(s.Custom) && loaded.Active.Members == SpinStyle.Tips &&
                    loaded.Layers[1].Run == null, "editable controls and external data roundtrip");
                Near((loaded.Active.Value(f.Time) - layer.Value(f.Time)).Length, 0, "roundtrip magnetization");
            }
            s.Custom = new[] { new V() };
            Invalid(() => new SpinRun(s));
            s.Sweep = Sweep.Single;
            s.XY = 1e12;
            Invalid(() => new SpinRun(s));
        }
    }
}

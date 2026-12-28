using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using V = System.Windows.Media.Media3D.Vector3D;

namespace Bloch
{
    static partial class Tests
    {
        static int checks;
        static void Check(bool pass, string name)
        {
            if (!pass) throw new Exception("Failed: " + name);
            checks++;
        }
        static void Near(double result, double expected, string name)
        {
            Check(Math.Abs(result - expected) < 1e-10, name);
        }
        static void Invalid(Action action)
        {
            try { action(); }
            catch (InvalidDataException) { checks++; return; }
            throw new Exception("Invalid input was accepted.");
        }
        static Track Read(string csv, double duration = 5)
        {
            var table = new CsvTable(new StringReader(csv));
            return table.Map(table.Header, table.Columns, duration);
        }

        static Figure Example()
        {
            var f = new Figure { Time = 1.5, Grid = true };
            f.Layers.Add(new Layer { Name = "Theory & <α>", Sampling = Sampling.Linear,
                Data = Read("t,mx,my,mz\n0,0,0,1\n1,0,0,0\n3,0,0,-0.5") });
            f.Layers.Add(new Layer { Name = "Trial", Color = 1, Offset = -.5, Stroke = Stroke.Points,
                Data = Read("0,0,1\n.5,0,0\n1,0,0", 4) });
            return f;
        }

        static void ModelChecks()
        {
            var clock = new PreviewClock();
            clock.Reset();
            double elapsed = 0, shown = 0;
            for (int i = 0; i < 180; i++)
            {
                double delta = i % 11 == 10 ? .042 : .016;
                elapsed += delta;
                double next = clock.Advance(elapsed);
                if (next <= shown || next - shown > .030 || Math.Abs(elapsed - next) > .041)
                    throw new Exception("Playback pacing drifted");
                shown = next;
            }
            Near(clock.Advance(elapsed + 1), elapsed + 1, "recover from window stall");
            clock.Reset();
            for (int i = 1; i <= 60; i++) clock.Advance(i / 60.0);
            double afterHitch = clock.Advance(1.088);
            Check(afterHitch > 1 && afterHitch < 1.030, "absorb an isolated delayed preview update");
            for (int i = 1; i <= 60; i++) shown = clock.Advance(1.088 + i / 60.0);
            Check(Math.Abs(shown - 2.088) < .002, "recover without lasting clock drift");
            var t = Read("# test\n\"Mx\",ignored,Mz,Time,My\n.25,\"text, more\",0,-1,0\n.5,,0,2,0");
            Near(t.Start, -1, "reordered time");
            Near(t.Sample(.5, Sampling.Linear).X, .375, "linear");
            Near(t.Sample(.5, Sampling.Hold).X, .25, "hold");
            Near(t.Sample(2, Sampling.Hold).X, .5, "endpoint");
            Near(Read("0,0,0").Peak, 0, "zero static");
            Invalid(() => Read("0,0,0,1\n0,0,0,2"));
            Invalid(() => Read("2,0,0,1\n1,0,0,2"));
            Invalid(() => Read("NaN,0,1"));
            Invalid(() => Read("0,0,1\n1,2,3,4"));
            Invalid(() => Read("1,0,0\n0,0,1", 0));
            Invalid(() => Read("1,0,0\n1e999,0,1"));
            var a = new V(1, 0, 0);
            Check(double.IsNaN(Figure.Measure(Channel.Angle, new V(), a)), "undefined angle");
            Near(Figure.Measure(Channel.Angle, -a, a), 180, "antipodal angle");
            Near(Figure.Measure(Channel.Separation, -a, a), 2, "separation");
            var f = Example();
            Near(f.Duration, 4, "union");
            TimingChecks();
            var moving = f.Copy();
            moving.Orbit();
            var home = moving.View;
            moving.Seek(moving.Start + moving.Duration * .125);
            Near(moving.View.Yaw, home.Yaw + Math.PI / 4, "continuous orbit");
            Near(moving.Active.Value(moving.Time).Length, f.Active.Value(moving.Time).Length, "independent camera");
            Check(f.Keys.Count == 0, "independent camera track");
            f.Keys.Add(0, new Camera(3, 0, .5));
            f.Keys.Add(3, new Camera(-3, .4, 2));
            f.Seek(1.5);
            Near(f.View.Yaw, Math.PI, "cross the yaw seam");
            Near(f.View.Zoom, 1, "log zoom");
            Near(f.Layers[1].Value(f.Time).X, .5, "offset");
            var copy = f.Copy();
            copy.Active.Width = 3;
            Near(f.Active.Width, 1, "independent style");
            using (var stream = new MemoryStream())
            {
                Project.Save(f, stream);
                stream.Position = 0;
                var saved = Project.Load(stream);
                Check(saved.Plots.Count == 0, "hidden plots persist");
                var legacy = XDocument.Parse(Encoding.UTF8.GetString(stream.ToArray()).TrimStart('\uFEFF'));
                legacy.Root.Attribute("angles").Remove();
                legacy.Root.Attribute("plots").Remove();
                legacy.Root.SetAttributeValue("channel", "Y");
                legacy.Root.SetAttributeValue("speed", 2);
                using (var old = new MemoryStream(Encoding.UTF8.GetBytes(legacy.ToString())))
                {
                    var single = Project.Load(old);
                    Check(!single.Angles, "no overlay added to legacy figures");
                    Near(single.PlaybackSeconds, 2, "legacy 2x speed becomes runtime");
                    Check(single.Plots.Count == 1 && single.Plots[0] == Channel.Y, "legacy plot retained");
                }
                using (var multi = new MemoryStream())
                {
                    var list = f.Copy();
                    list.Angles = true;
                    list.RunSeconds = 7.125;
            list.Plots.AddRange(new[] { Channel.Z, Channel.Theta, Channel.X, Channel.Phi, Channel.Angle });
                    Project.Save(list, multi);
                    multi.Position = 0;
                    var result = Project.Load(multi);
                    Check(result.Angles && !f.Angles, "save and restore angle overlay");
                    Near(result.PlaybackSeconds, 7.125, "save runtime");
                    Near(result.Duration, 4, "runtime does not change the data clock");
            Check(f.Plots.Count == 0 && string.Join(",", result.Plots) == "Z,Theta,X,Phi,Angle", "independent ordered panels");
                    result.Plots.Add(Channel.Z);
                    Invalid(result.Validate);
                }
                Check(saved.Grid && saved.Active.Name == f.Active.Name && saved.Layers.Count == 2, "round trip");
                Near(saved.Active.Value(saved.Time).Z, -.125, "irregular time");
                Near(saved.Layers[1].Offset, -.5, "offset retained");
                Near(saved.CameraAt(1.5).Pitch, .2, "camera keys retained");
                var damaged = Encoding.UTF8.GetString(stream.ToArray()).Replace("version=\"1\"", "version=\"5\"");
                Invalid(() => Project.Load(new MemoryStream(Encoding.UTF8.GetBytes(damaged))));
            }
        }

        static void TimingChecks()
        {
            var f = Bloch.Example.Create();
            Near(f.PlaybackSeconds, 5, "five-second example");
            Near(f.Duration, 10, "original example time axis");
            f.RunSeconds = 0;
            Invalid(f.Validate);
            Invalid(() => new FramePlan(MovieFormat.Gif, 0, 20));
            Invalid(() => new FramePlan(MovieFormat.PngSequence, 1, double.NaN));
            Invalid(() => new FramePlan(MovieFormat.PngSequence, 9999, 120));
            var plan = new FramePlan(MovieFormat.PngSequence, 1.25, 7);
            Check(plan.Count == 9 && plan.Ticks(plan.Count) == 12500000, "fractional frame count covers full runtime");
            Near(plan.Rate, 7.2, "effective playback rate");
            f = new Figure { Time = 2 };
            f.Layers.Add(new Layer { Name = "Pulse", Offset = 2, Sampling = Sampling.Hold,
                Data = Read("t,x,y,z\n-1,0,0,1\n0,0,0,0\n2,1,0,-1") });
            f.Orbit();
            var motion = new Animation(f, 192, plan, false);
            var frame = motion.Sample(5);
            Near(frame.Time, 1 + 5.0 / 3, "sample at frame time on offset trajectory");
            Near(frame.Active.Value(frame.Time).X, 1.0 / 3, "interpolate irregular XYZ before projection");
            Near(frame.View.Yaw, f.CameraAt(frame.Time).Yaw, "camera follows sample timestamp");
            Check(f.Active.Sampling == Sampling.Hold && f.Time == 1, "sampling leaves source unchanged");
            frame = new Animation(f, 192, plan, false, false, false).Sample(5);
            Near(frame.Active.Value(frame.Time).X, 0, "respect held samples on request");
            var gif = new FramePlan(MovieFormat.Gif, .53, 30);
            using (var stream = new MemoryStream())
            {
                new Animation(f, 128, gif, false).Write(stream, i => { });
                stream.Position = 0;
                var decoder = new GifBitmapDecoder(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                int sum = 0;
                for (int i = 0; i < decoder.Frames.Count; i++)
                {
                    Near(gif.Fraction(i), sum / 53.0, "GIF sample follows encoded delay");
                    sum += (ushort)((BitmapMetadata)decoder.Frames[i].Metadata).GetQuery("/grctlext/Delay");
                }
                Check(sum == 53 && decoder.Frames.Count == 16, "30 fps GIF without accumulated drift");
            }
        }

        static partial void GraphicsChecks();
        static partial void EditorChecks();

        [STAThread]
        public static int Main(string[] args)
        {
            try
            {
                Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
                if (args.Length == 1 && args[0] == "--video")
                {
                    VideoChecks();
                    Console.WriteLine("Passed {0} video checks.", checks);
                    return 0;
                }
                if (args.Length == 1 && args[0] == "--live")
                {
                    LiveBenchmark();
                    return 0;
                }
                if (args.Length == 1 && args[0] == "--benchmark")
                {
                    Benchmark();
                    return 0;
                }
                if (args.Length == 1 && args[0] == "--windows")
                {
                    WindowChecks();
                    Console.WriteLine("Passed {0} desktop checks.", checks);
                    return 0;
                }
                ModelChecks();
                SimulationChecks();
                DriveChecks();
                PulseChecks();
                ReferenceFrameChecks();
                if (args.Length > 0 && !string.IsNullOrEmpty(args[0]))
                {
                    var t = Read(File.ReadAllText(args[0]), 15);
                    Check(t.Count == 1800 && t.End == 15, "external reference timing");
                    double error = 0;
                    for (int i = 0; i < t.Count; i++) error = Math.Max(error, Math.Abs(t.At(i).Length - .5));
                    Console.WriteLine("Reference: {0} samples, peak magnitude error {1:G4}", t.Count, error);
                    Check(error < .0001, "external reference length");
                }
                GraphicsChecks();
                EditorChecks();
                Console.WriteLine("Passed {0} checks.", checks);
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Bloch
{
    static partial class Tests
    {
        // A real, off-screen HWND exercises WPF's display clock and editor loop.
        // These are UI-thread delivery intervals, not a measurement of physical scan-out.
        static void LiveBenchmark()
        {
            new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var window = new Window { Width = 1400, Height = 880, Left = -30000, Top = -30000,
                ShowInTaskbar = false, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual };
            Console.WriteLine("Rendering tier " + (RenderCapability.Tier >> 16));
            var editor = new Editor(window, Bloch.Example.Create());
            window.Show();
            LiveRun(editor, "Demo");
            editor.Edit(f => f.Plots.AddRange(new[] { Channel.X, Channel.Y, Channel.Z }));
            LiveRun(editor, "XYZ");
            editor.Edit(f => f.Orbit());
            LiveRun(editor, "Orbit with XYZ");
            editor.Edit(f => f.Angles = true);
            LiveRun(editor, "Orbit with XYZ and angles");
            editor.Edit(f => { f.Plots.Clear(); f.Plots.AddRange(new[] { Channel.Theta, Channel.Phi }); });
            LiveRun(editor, "Orbit with angle labels and both angle plots");
            var echo = EchoFigure();
            editor.Edit(f => { f.Layers = echo.Layers; f.Keys.Clear(); f.View = echo.View; f.Plots = echo.Plots; });
            LiveRun(editor, "Echo with 41 vectors and two panels");
            editor.Edit(f => f.Frame = new ReferenceFrame(true, 3000));
            LiveRun(editor, "Lab echo with 41 vectors and two panels");
            editor.Edit(f=>{
                f.Layers.Clear(); f.Plots.Clear(); f.Angles=false;
                var pulse=new Layer {Name="Inversion",Forecast=true,FieldArrow=true};
                pulse.SetRun(new SpinRun(Sequence.Inversion(true)));
                f.Frame=new ReferenceFrame(true,10000000);
                f.Layers.Add(pulse); f.Selected=0; f.RunSeconds=5;
            });
            ((Button)editor.Root.FindName("Simulate")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            ((Button)editor.Root.FindName("Analyze")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            LiveRun(editor,"Live 15-turn pulse and analysis");
            var drive=DriveExample();
            editor.Edit(f=> { f.Layers=drive.Layers; f.Frame=drive.Frame; f.Plots=drive.Plots; });
            LiveRun(editor,"Linear drive with RWA comparison");
            editor.Edit(f=>{
                var s=Sequence.Example(1);
                s.Drive=DriveModel.Linear;
                f.Active.SetRun(new SpinRun(s));
                f.Frame=new ReferenceFrame(false,1e7);
            });
            LiveRun(editor,"1 ms linear drive at 10 MHz");
            window.Hide();
        }

        static void LiveRun(Editor editor, string name)
        {
            editor.Seek(0);
            var play = (Button)editor.Root.FindName("Play");
            var ticks = new List<double>();
            var steps = new List<double>();
            var pulses = new List<double>();
            var pump = new DispatcherFrame();
            var stop = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.5) };
            stop.Tick += delegate { stop.Stop(); pump.Continue = false; };
            double before = 0, prior = 0, render = 0;
            int gen = GC.CollectionCount(0);
            var time = Stopwatch.StartNew();
            EventHandler measure = (s,e) => {
                double t = time.Elapsed.TotalMilliseconds;
                double position = editor.Scene.Time;
                double now = ((RenderingEventArgs)e).RenderingTime.TotalMilliseconds;
                if (position == prior) return;
                if (before >= 500)
                {
                    ticks.Add(t - before);
                    steps.Add(position - prior);
                    pulses.Add(now - render);
                }
                before = t;
                prior = position;
                render = now;
            };
            play.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            CompositionTarget.Rendering += measure;
            stop.Start();
            Dispatcher.PushFrame(pump);
            CompositionTarget.Rendering -= measure;
            play.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (ticks.Count < 2) throw new Exception("No playback in window");
            ticks.Sort();
            steps.Sort();
            pulses.Sort();
            Console.WriteLine("WPF presentation times (ms): {0:F2} min, {1:F2} median, {2:F2} p95, {3:F2} max",
                pulses[0], pulses[pulses.Count / 2], pulses[pulses.Count * 95 / 100], pulses.Last());
            Console.WriteLine(string.Format(Numbers.Invariant,
                "{0}: {1} updates, {2:F1}/s, median {3:F2} ms, p95 {4:F2} ms, max {5:F2} ms, >25ms {6}, step p95 {7:F2}x median, largest {8:F2}x, GC0 {9}",
                name, ticks.Count, 1000/ticks.Average(), ticks[ticks.Count/2], ticks[ticks.Count*95/100], ticks.Last(),
                ticks.Count(t => t > 25), steps[steps.Count*95/100]/steps[steps.Count/2],
                steps.Last()/steps[steps.Count/2], GC.CollectionCount(0)-gen));
        }
    }
}

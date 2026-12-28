using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace Bloch
{
    static partial class Tests
    {
        static void Capture(Grid root, int width, int height, string file)
        {
            for (int pass = 0; pass < 2; pass++)
            {
                root.InvalidateMeasure();
                // A disconnected visual has no window to propagate nested grid invalidations.
                var timeline = (Border)root.FindName("Timeline");
                var center = (FrameworkElement)timeline.Parent;
                center.InvalidateMeasure();
                ((FrameworkElement)center.Parent).InvalidateMeasure();
                root.Measure(new Size(width, height));
                root.Arrange(new Rect(0, 0, width, height));
                root.UpdateLayout();
            }
            Project.WriteFile(Path.GetFullPath("out/" + file + ".png"), s => Export.WriteBitmap(root, width, height, s));
        }

        static partial void EditorChecks()
        {
            var editor = new Editor(null, Bloch.Example.Create());
            var root = editor.Root;
            Action<string> click = name => ((Button)root.FindName(name)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Capture(root, 1400, 880, "minimal");
            Check(editor.Scene.Plots.Count == 0, "minimal default");
            SimulatorLayout();
            PulseLayouts();
            var linear=new Editor(null,DriveExample());
            Action<string> driveClick=name=>((Button)linear.Root.FindName(name)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            driveClick("Simulate");
            driveClick("Analyze");
            driveClick("SwitchPanel");
            Capture(linear.Root,1400,910,"linear-editor");
            Check(((TextBlock)linear.Root.FindName("RwaReadout")).Text.Contains("°"),"live RWA angle");
            linear.Edit(f=>{f.Theme=3; f.Frame=new ReferenceFrame(true,1e6);});
            Capture(linear.Root,980,620,"linear-compact");
            driveClick("Analyze");
            driveClick("SwitchPanel");
            linear.Edit(f=>{f.Theme=0; f.Frame=new ReferenceFrame(false,1e7);
                f.Active.Name="Spin echo"; f.Active.SetRun(new SpinRun(Sequence.IdealEcho())); f.Seek(.00042);});
            Capture(linear.Root,1400,880,"ideal-editor");
            var angles = (CheckBox)root.FindName("Angles");
            Check(!editor.Scene.Angles && angles.IsChecked == false, "angles are optional");
            angles.IsChecked = true;
            angles.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            Check(editor.Scene.Angles, "enable angles");
            Capture(root, 1400, 880, "angles");
            editor.Edit(f => f.Plots.AddRange(new[] { Channel.Theta, Channel.Phi }));
            Capture(root, 1400, 880, "angle-plots");
            click("Undo");
            editor.Edit(f => f.Theme = 1);
            Capture(root, 1180, 760, "angles-dark");
            foreach (int theme in new[] { 2, 3 })
            {
                editor.Edit(f => f.Theme = theme);
                var p = new Palette(editor.Scene);
                Check(p.Minimal && p.Paper == (theme == 2 ? "#F8F8F8" : "#141414"), "minimal paper");
                using (var file = new MemoryStream())
                {
                    Project.Save(editor.Scene, file);
                    file.Position = 0;
                    Check(Project.Load(file).Theme == theme, "save minimal palette");
                }
                Capture(root, 1400, 880, theme == 2 ? "minimal-light" : "minimal-dark");
                click("Undo");
            }
            click("Undo");
            click("Undo");
            Check(!editor.Scene.Angles && angles.IsChecked == false, "undo angles");
            editor.Edit(f => f.Plots.Add(Channel.X));
            Capture(root, 1400, 880, "editor");
            editor.Edit(f => f.Plots.AddRange(new[] { Channel.Y, Channel.Z }));
            Capture(root, 1400, 880, "plots");
            Check(((Grid)root.FindName("Plot")).TranslatePoint(new Point(), root).Y < 625, "three panels fit");
            var layout = new PlotLayout(editor.Scene, 800, 240);
            double x = layout.X(6.8);
            Near(layout.Time(x), 6.8, "shared scrubber time");
            Check(layout.Cursor(6.8, false).Marks.FindAll(m => m.Radius > 0 && m.Points[0].X == x).Count == 4,
                "playhead and three component markers share time");
            click("Undo");
            editor.Edit(f => f.Dark = !f.Dark);
            editor.Edit(f => { f.Orbit(); f.Seek(6.8); });
            Capture(root, 1180, 700, "dark");
            var plot = (Grid)root.FindName("Plot");
            Check(plot.ActualHeight <= 96 && plot.ActualHeight >= 84, "short window graph reflow");
            Check(editor.Scene.Dark, "theme");
            click("Undo");
            click("Next");
            Near(editor.Scene.Time, 409.0 / 60, "step forward");
            click("Prev");
            Near(editor.Scene.Time, 6.8, "step back");
            click("Top");
            Near(editor.Scene.View.Pitch, Math.PI / 2, "top camera");
            click("Duplicate");
            Check(editor.Scene.Layers.Count == 3 && editor.Scene.Selected == 2, "duplicate and select");
            click("Undo");
            Check(editor.Scene.Layers.Count == 2 && editor.Scene.Selected == 0, "undo");
            click("Redo");
            click("Remove");
            Check(editor.Scene.Layers.Count == 2, "redo and remove");
            var track = Read("0,0,0,1\n1,0,0,-1");
            editor.ImportTrack(track, "Trial", Sampling.Linear, false);
            editor.Seek(.5);
            Check(editor.Scene.Layers.Count == 1 && !editor.Scene.Demo, "replace demo");
            Check(((TextBox)root.FindName("Duration")).Text == "1" && !editor.Scene.RunSeconds.HasValue, "first import follows data time");
            Near(editor.Scene.Active.Value(editor.Scene.Time).Length, 0, "crossing origin");
            editor.ImportTrack(track, "Reference", Sampling.Hold, false);
            editor.Edit(f => { f.Active.Stroke = Stroke.Dashed; f.Plots.Add(Channel.Separation); });
            editor.ImportTrack(Read("1,0,0"), "Updated", Sampling.Hold, true);
            Check(editor.Scene.Active.Stroke == Stroke.Dashed && editor.Scene.Active.Name == "Reference", "reload retains style");
            var before = editor.Scene;
            Invalid(() => editor.Edit(f => f.Active.Scale = -1));
            Check(editor.Scene == before, "failure preserves previous figure");
            editor.Edit(f => f.Dark = !f.Dark);
            root.SetValue(System.Windows.Documents.TextElement.FontFamilyProperty, new System.Windows.Media.FontFamily("Cambria"));
            Capture(root, 980, 620, "compact");
            editor.Edit(f => f.Plots.AddRange(new[] { Channel.Y, Channel.Z, Channel.Length, Channel.Angle,
                Channel.Theta, Channel.Phi }));
            Capture(root, 980, 620, "eight");
            Check(editor.Scene.Plots.Count == 8 && plot.ActualHeight >= 290, "eight panels at minimum window size");
            click("Undo");
            click("Focus");
            Check(((Border)root.FindName("Timeline")).Visibility == Visibility.Collapsed, "presentation");
            click("Focus");
            editor.ImportTrack(Read("0,0,0"), "Zero", Sampling.Hold, true);
            click("Remove");
            editor.ImportTrack(Read("0,0,0"), "Zero", Sampling.Hold, true);
            Check(!((Button)root.FindName("Play")).IsEnabled, "still disables playback");
            Check(!((TextBox)root.FindName("Duration")).IsEnabled, "still disables duration");
        }

        static void PulseLayouts()
        {
            var editor = new Editor(null,Bloch.Example.Create());
            var root=editor.Root;
            Action<string> click=id=>((Button)root.FindName(id)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Action<string> check=id=>{
                var box=(CheckBox)root.FindName(id);
                box.IsChecked=box.IsChecked!=true;
                box.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            };
            click("Simulate");
            editor.Edit(f=>{
                f.Active.SetRun(new SpinRun(Sequence.Inversion(true)));
                f.Frame=new ReferenceFrame(true,1e7);
                f.Seek(.93e-6);
            });
            click("Analyze");
            Capture(root,1400,880,"pulse-analysis");
            Check(((TextBlock)root.FindName("Unitary")).Text.Contains("i"),"unitary readout");
            check("FieldArrow");
            check("AxisGuide");
            click("PinWave");
            var baseline=editor.Scene.Active.Run;
            click("ProbeMode");
            Check(editor.Scene.Active.Pin==baseline && editor.Scene.Active.Run.Sequence.Probe==0,"independent pulse pin");
            click("Rotating");
            check("Snap");
            Capture(root,1400,880,"probe-analysis");
            click("Probe2");
            Check(editor.Scene.Active.VectorColor==1,"isolating X retains probe color");
            Near(editor.Scene.Active.Value(editor.Scene.Start).X,1,"isolated X");
            click("Probe0");
            click("Focus");
            Capture(root,1250,760,"pulse-focus");
            Check(editor.Scene.WavePlacement==2,"presentation adds program inset");
            click("FocusExit");
            Check(editor.Scene.WavePlacement==0,"focus returns to editor");
            click("SingleMode");
            click("Analyze");
            click("PinWave");
            click("Advanced");
            check("LinkY");
            check("Drive0");
            check("Show1");
            var seq=editor.Scene.Active.Run.Sequence;
            Check(seq.SeparateY && seq.Muted==1 && seq.Hidden==2,"channel calibration and mute independent");
            Near(editor.Scene.Active.Run.Final(0).Z,1,"muted pulse");
            Capture(root,980,620,"pulse-compact");
            click("Advanced");
            click("Analyze");
            editor.Edit(f=>{
                var s=Sequence.Example(3);
                s.Sweep=Sweep.Grid; s.Count=17;
                f.Active.SetRun(new SpinRun(s));
                f.Active.Members=SpinStyle.Fan;
                f.Active.Inspect=78;
                f.Active.FieldArrow=f.Active.AxisGuide=false;
                f.Theme=1;
                f.Seek(.00032);
            });
            Capture(root,1440,1000,"ensemble-analysis");
            Check(((TextBlock)root.FindName("StateLabel")).Text.Contains("79"),"member shown");
            check("Inspect");
            Capture(root,1120,780,"ensemble-mean");
            Check(((TextBlock)root.FindName("Amplitudes")).Visibility==Visibility.Collapsed,"no ensemble spinor");
            var layer=editor.Scene.Active;
            var preview = new SpinRun(layer.Run.Sequence,null,true,default(System.Threading.CancellationToken),78);
            Check(preview.Inspected>=0 && preview.Members[preview.Inspected]==layer.Run.Members[78],"preview includes selection");
            editor.Edit(f=>f.Frame=new ReferenceFrame(true,1e8));
            Capture(root,1120,780,"dense-analysis");
        }

        static void SimulatorLayout()
        {
            var editor = new Editor(null, Bloch.Example.Create());
            var root = editor.Root;
            Action<string> click = name => ((Button)root.FindName(name)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            click("Simulate");
            Check(editor.Scene.Active.Run != null && editor.Scene.Layers.Count == 1, "start simulation");
            Capture(root, 1400, 880, "simulation");
            var run = editor.Scene.Active.Run;
            var t = editor.Scene.Time;
            var view = editor.Scene.View;
            click("Lab");
            Check(editor.Scene.Frame.Lab && editor.Scene.Frame.Hz == 1e7 && editor.Scene.Active.Run == run &&
                editor.Scene.Time == t && editor.Scene.View.Equals(view) && !editor.Playing, "lab toggle preserves paused simulation");
            Capture(root, 1400, 880, "simulation-lab");
            click("Rotating");
            Check(!editor.Scene.Frame.Lab && editor.Scene.Active.Run == run, "return to rotating view without rerunning");
            editor.Edit(f => { f.Active.SetRun(new SpinRun(Sequence.Example(3))); f.Seek(.00038); });
            Capture(root, 1400, 880, "echo");
            editor.Edit(f => { f.Plots.AddRange(new[] { Channel.Bx, Channel.X }); f.Seek(.00026); });
            click("Simulate");
            Capture(root, 1400, 880, "echo-plots");
            click("Simulate");
            editor.Edit(f => f.Theme = 3);
            Capture(root, 980, 620, "small-simulation");
            click("Lab");
            Capture(root, 980, 620, "lab-compact");
            click("Rotating");
            click("Simulate");
            Check(editor.Scene.Active.Run != null && ((Grid)root.FindName("Plot")).Visibility == Visibility.Visible, "return to figure");
            click("EditControls");
            click("Clear");
            Check(editor.Scene.Active.Run.Sequence.Input.Peak == 0, "clear selected row");
            click("Undo");
            Check(editor.Scene.Active.Run.Sequence.Input.Peak == 1, "undo row edit");
        }
    }
}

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
            Check(editor.Scene.Frame.Lab && editor.Scene.Frame.Hz == 3000 && editor.Scene.Active.Run == run &&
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

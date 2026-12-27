using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Bloch
{
    static partial class Tests
    {
        static void DialogCheck(Window owner, string title, string capture, bool accept)
        {
            owner.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => {
                var dialog = owner.OwnedWindows.OfType<Window>().Single(w => w.IsVisible);
                Check(dialog.Title == title, "dialog title");
                var content = (FrameworkElement)dialog.Content;
                if (title == "Export figure")
                {
                    var panel = (StackPanel)((ScrollViewer)content).Content;
                    var fields = (StackPanel)panel.Children[1];
                    var plots = fields.Children.OfType<CheckBox>().First();
                    Check(plots.IsEnabled && plots.IsChecked == false, "plot export starts unchecked");
                    plots.IsChecked = true;
                    plots.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                    Check(fields.Children.OfType<TextBlock>().Any(t => t.Text.StartsWith("88 × 139")), "dimensions follow selection");
                    content.UpdateLayout();
                }
                Project.WriteFile(Path.GetFullPath("out/" + capture + ".png"), s =>
                    Export.WriteBitmap(content, (int)content.ActualWidth, (int)content.ActualHeight, s));
                var box = (StackPanel)((ScrollViewer)content).Content;
                var buttons = (StackPanel)box.Children[box.Children.Count - 1];
                if (!accept) { dialog.DialogResult = false; return; }
                var confirm = buttons.Children.OfType<Button>().Single(b => b.IsDefault);
                confirm.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (dialog.IsVisible) dialog.DialogResult = false;
            }));
        }

        // Optional integration checks, run only in an interactive Windows session.
        static void WindowChecks()
        {
            new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var owner = new Window { Width = 1200, Height = 810, Left = -30000, Top = -30000,
                ShowInTaskbar = false, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual };
            var editor = new Editor(owner, Bloch.Example.Create());
            owner.Show();
            var play = (Button)editor.Root.FindName("Play");
            var before = editor.Scene.Time;
            var pump = new DispatcherFrame();
            var pause = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(550) };
            pause.Tick += delegate { pause.Stop(); pump.Continue = false; };
            play.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            pause.Start();
            Dispatcher.PushFrame(pump);
            Check(editor.Scene.Time > before && editor.Scene.Time < editor.Scene.End, "display-synchronized playback");
            Action<string> click = key => ((Button)editor.Root.FindName(key)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            double at = editor.Scene.Time;
            click("Theme");
            Check(editor.Playing && editor.Scene.Dark && editor.Scene.Time == at, "theme keeps the live playhead");
            click("Undo");
            Check(editor.Playing && !editor.Scene.Dark, "undo keeps playing");
            click("Redo");
            click("Duplicate");
            click("Remove");
            click("Top");
            Check(editor.Playing && editor.Scene.Dark && editor.Scene.Layers.Count == 2, "editing keeps playing");
            click("Theme");
            click("Home");
            var duration = (TextBox)editor.Root.FindName("Duration");
            duration.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, Environment.TickCount, null, duration)
                { RoutedEvent = Keyboard.GotKeyboardFocusEvent });
            duration.Text = "3.75";
            duration.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, Environment.TickCount, duration, null)
                { RoutedEvent = Keyboard.LostKeyboardFocusEvent });
            Check(editor.Playing && editor.Scene.PlaybackSeconds == 3.75 && editor.Scene.Time == at, "live duration edit");
            click("Undo");
            Check(editor.Playing && duration.Text == "5", "undo duration");
            var plots = (Button)editor.Root.FindName("Plots");
            plots.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var menu = plots.ContextMenu;
            Check(menu != null && menu.IsOpen, "plot menu opens");
            menu.IsOpen = false;
            ((MenuItem)menu.Items[0]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            owner.UpdateLayout();
            Check(editor.Playing && editor.Scene.Plots.Count == 3 && ((Grid)editor.Root.FindName("Plot")).ActualHeight > 160, "XYZ preset keeps playing");
            editor.Seek(1);
            var resume = new DispatcherFrame();
            var wait = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
            wait.Tick += delegate { wait.Stop(); resume.Continue = false; };
            wait.Start();
            Dispatcher.PushFrame(resume);
            Check(editor.Playing && editor.Scene.Time > 1 && editor.Scene.Time < 3, "clock advances after live edits and seek");
            click("Play");
            Check(!editor.Playing, "explicit pause");
            string csv = Path.GetFullPath("out/trial.csv");
            File.WriteAllText(csv, "time,x,y,z\n0,1,0,0\n.2,0,0,1\n.5,0,1,0\n");
            DialogCheck(owner, "Import trajectory", "import", true);
            editor.OpenFile(csv, false);
            Check(editor.Scene.Active.Data.Count == 3 && editor.Scene.Time == .5, "import dialog");
            Check(editor.Scene.Active.Sampling == Sampling.Linear && duration.Text == "0.5", "use CSV timing with XYZ interpolation");
            DialogCheck(owner, "Export figure", "export", false);
            editor.ExportFigure();
            editor.Edit(f => { f.Dark = true; f.Orbit(); });
            string path = Path.GetFullPath("out/motion.gif");
            editor.RenderAnimation(new Animation(editor.Scene, 240, new FramePlan(MovieFormat.Gif, .5, 10), false, true), path);
            Check(File.ReadAllBytes(path).Last() == 0x3b, "animation worker");
            DialogCheck(owner, "Reload trajectory", "reload", true);
            editor.OpenFile(csv, true);
            Check(editor.Scene.Keys.Count == 5, "reload keeps camera track");
            owner.Hide();
        }
    }
}

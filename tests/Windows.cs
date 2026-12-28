using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Bloch
{
    static partial class Tests
    {
        static void CapturePopup(Button button, string name, bool dark)
        {
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var menu = button.ContextMenu;
            Check(menu != null && menu.IsOpen, "open " + name);
            menu.UpdateLayout();
            var rendered = new RenderTargetBitmap((int)Math.Ceiling(menu.ActualWidth),
                (int)Math.Ceiling(menu.ActualHeight), 96, 96, PixelFormats.Pbgra32);
            rendered.Render(menu);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(rendered));
            Project.WriteFile(Path.GetFullPath("out/" + name + ".png"), png.Save);
            // Check the actual gutter pixels. The stock template paints its own
            // pale strip even when the ContextMenu's Background is dark.
            var palette = new Palette(dark);
            var panel = Palette.Rgb(palette.Panel);
            var pixels = new byte[4 * rendered.PixelHeight];
            rendered.CopyPixels(new Int32Rect(7, 1, 1, rendered.PixelHeight - 2), pixels, 4, 0);
            Check(Enumerable.Range(0, rendered.PixelHeight - 2).All(i =>
                pixels[4*i] == panel.B && pixels[4*i+1] == panel.G && pixels[4*i+2] == panel.R && pixels[4*i+3] == 255),
                "themed menu gutter " + name);
            Check(menu.Items.OfType<MenuItem>().All(row => ((SolidColorBrush)row.Foreground).Color == Palette.Rgb(palette.Ink)),
                "readable menu labels " + name);
            menu.IsOpen = false;
        }

        static void DialogCheck(Window owner, string title, string capture, bool accept)
        {
            owner.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => {
                var dialog = owner.OwnedWindows.OfType<Window>().Single(w => w.IsVisible);
                Check(dialog.Title == title, "dialog title");
                var content = (FrameworkElement)dialog.Content;
                if (title == "About Bloch Studio")
                {
                    var panel = (StackPanel)((ScrollViewer)content).Content;
                    var notes = ((StackPanel)panel.Children[1]).Children.OfType<TextBlock>().Skip(1);
                    string shown = string.Join(" ", notes.Select(t => t.Text));
                    string expected = File.ReadAllText("LICENSE").Replace("\r", "").Trim().Replace("\n\n", " ").Replace('\n',' ');
                    Check(shown == expected, "portable app shows the complete repository license");
                }
                if (title == "Export figure")
                {
                    var panel = (StackPanel)((ScrollViewer)content).Content;
                    var fields = (StackPanel)panel.Children[1];
                    var plots = fields.Children.OfType<CheckBox>().First();
                    Check(plots.IsEnabled && plots.IsChecked == false, "plot export starts unchecked");
                    plots.IsChecked = true;
                    plots.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                    Check(fields.Children.OfType<TextBlock>().Any(t => t.Text.StartsWith("88 × 139")), "dimensions follow selection");
                    var controls = fields.Children.OfType<CheckBox>().FirstOrDefault(c => c.Content.ToString().Contains("three controls"));
                    if (controls != null)
                    {
                        controls.IsChecked = true;
                        controls.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                        Check(fields.Children.OfType<TextBlock>().Any(t => t.Text.StartsWith("88 × 185")), "include control fields in export");
                    }
                    var rows = fields.Children.OfType<DockPanel>().ToArray();
                    var format = (Button)rows[0].Children[1];
                    var runtime = (TextBox)rows[3].Children[1];
                    var rate = (TextBox)rows[4].Children[1];
                    var reference = (Button)rows[6].Children[1];
                    var frequency = (TextBox)rows[7].Children[1];
                    bool wasLab = rows[7].Visibility == Visibility.Visible;
                    Check(wasLab == (capture == "simulation-export"), "export inherits current reference frame " +
                        capture + " " + rows[7].Visibility + " " + frequency.Text);
                    reference.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    var frameMenu = reference.ContextMenu;
                    frameMenu.IsOpen = false;
                    ((MenuItem)frameMenu.Items[wasLab ? 0 : 1]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                    Check((rows[7].Visibility == Visibility.Visible) != wasLab, "override export frame");
                    if (!wasLab) frequency.Text = "100";
                    Check(rows[3].Visibility == Visibility.Collapsed, "duration hidden on stills");
                    foreach (int index in new[] { 3, 4, 5 })
                    {
                        format.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        var menu = format.ContextMenu;
                        Check(menu != null && menu.IsOpen, "open export formats");
                        menu.IsOpen = false;
                        ((MenuItem)menu.Items[index]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                        content.UpdateLayout();
                        Check(runtime.IsVisible && runtime.Text == "0.5" && rate.IsEnabled, "movie starts with preview duration");
                    }
                    runtime.Text = "1.25";
                    rate.Text = "7";
                    Check(fields.Children.OfType<TextBlock>().Any(t => t.Text.Contains("9 frames") && t.Text.Contains("7.2 fps")),
                        "export reports effective fps");
                    Check(fields.Children.OfType<TextBlock>().Any(t => t.Text.Contains("Larmor turn")) != wasLab,
                        "fast lab playback warns about temporal aliasing");
                    Check(fields.Children.OfType<CheckBox>().Last().IsChecked == true, "interpolate by default");
                    content.UpdateLayout();
                }
                if (title == "Drive settings")
                {
                    var panel = (StackPanel)((ScrollViewer)content).Content;
                    var fields = (StackPanel)panel.Children[1];
                    var rows = fields.Children.OfType<DockPanel>().ToArray();
                    var toggles = fields.Children.OfType<CheckBox>().ToArray();
                    var selector = (Button)rows[0].Children[1];
                    var larmor = (TextBox)rows[1].Children[1];
                    var carrier = (TextBox)rows[2].Children[1];
                    Check(!toggles[1].IsEnabled && !carrier.IsEnabled,"resonant circular controls");
                    selector.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    var menu = selector.ContextMenu;
                    menu.IsOpen = false;
                    ((MenuItem)menu.Items[1]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                    larmor.Text="1 MHz";
                    Check(toggles[1].IsEnabled && carrier.Text==larmor.Text,"linear comparison with locked carrier");
                    toggles[0].IsChecked=false;
                    toggles[0].RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                    Check(carrier.IsEnabled,"independent carrier");
                    carrier.Text="1.1 MHz";
                    ((TextBox)rows[3].Children[1]).Text="15°";
                    toggles[1].IsChecked=true;
                    content.UpdateLayout();
                }
                if (title == "Spin ensemble")
                {
                    var panel = (StackPanel)((ScrollViewer)content).Content;
                    var fields = (StackPanel)panel.Children[1];
                    var rows = fields.Children.OfType<DockPanel>().ToArray();
                    var selector = (Button)rows[0].Children[1];
                    selector.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    var menu = selector.ContextMenu;
                    menu.IsOpen = false;
                    ((MenuItem)menu.Items[3]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                    ((TextBox)rows[1].Children[1]).Text = "11";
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

        static void PlayFor(int milliseconds)
        {
            var pump = new DispatcherFrame();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };
            timer.Tick += delegate { timer.Stop(); pump.Continue = false; };
            timer.Start();
            Dispatcher.PushFrame(pump);
        }

        // Optional integration checks, run only in an interactive Windows session.
        static void WindowChecks()
        {
            new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var owner = new Window { Width = 1200, Height = 810, Left = -30000, Top = -30000,
                ShowInTaskbar = false, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual };
            var editor = new Editor(owner, Bloch.Example.Create());
            editor.ThrowOnError = true;
            owner.Show();
            DialogCheck(owner, "About Bloch Studio", "about-license", true);
            ((Button)editor.Root.FindName("About")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var play = (Button)editor.Root.FindName("Play");
            var before = editor.Scene.Time;
            play.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            PlayFor(550);
            Check(editor.Scene.Time > before && editor.Scene.Time < editor.Scene.End, "display-synchronized playback");
            Action<string> click = key => {
                var button = (Button)editor.Root.FindName(key);
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (key != "Theme") return;
                var themes = button.ContextMenu;
                Check(themes != null && themes.Items.Count == 4, "four theme choices");
                themes.IsOpen = false;
                double whenSelected = editor.Scene.Time;
                ((MenuItem)themes.Items[editor.Scene.Dark ? 0 : 1]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Near(editor.Scene.Time, whenSelected, "changing the palette preserves time");
            };
            double at = editor.Scene.Time;
            var camera = editor.Scene.View;
            click("Lab");
            Check(editor.Playing && editor.Scene.Frame.Lab && editor.Scene.View.Equals(camera)
                && editor.Scene.Time == at, "switch frame while playing without moving camera");
            var hz = (TextBox)editor.Root.FindName("LarmorHz");
            hz.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, Environment.TickCount, null, hz)
                { RoutedEvent = Keyboard.GotKeyboardFocusEvent });
            hz.Text = "0.25";
            hz.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, Environment.TickCount, hz, null)
                { RoutedEvent = Keyboard.LostKeyboardFocusEvent });
            Check(editor.Scene.Frame.Hz == .25 && editor.Playing && editor.Scene.Time == at, "changing Hz keeps position");
            click("Rotating");
            Check(!editor.Scene.Frame.Lab && editor.Scene.Frame.Hz == .25 && editor.Playing, "retain Larmor frequency");
            click("Undo");
            Check(editor.Scene.Frame.Lab && editor.Playing, "undo restores frame during playback");
            click("Redo");
            Check(!editor.Scene.Frame.Lab, "redo restores rotating view");
            click("Theme");
            Check(editor.Playing && editor.Scene.Dark && editor.Scene.Time >= at, "theme keeps the live playhead");
            click("Undo");
            Check(editor.Playing && !editor.Scene.Dark, "undo keeps playing");
            click("Redo");
            click("Duplicate");
            click("Remove");
            click("Top");
            Check(editor.Playing && editor.Scene.Dark && editor.Scene.Layers.Count == 2, "editing keeps playing");
            click("Theme");
            click("Home");
            at = editor.Scene.Time;
            var duration = (TextBox)editor.Root.FindName("Duration");
            duration.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, Environment.TickCount, null, duration)
                { RoutedEvent = Keyboard.GotKeyboardFocusEvent });
            duration.Text = "3.75";
            duration.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, Environment.TickCount, duration, null)
                { RoutedEvent = Keyboard.LostKeyboardFocusEvent });
            Check(editor.Playing && editor.Scene.PlaybackSeconds == 3.75 && editor.Scene.Time == at, "live duration edit");
            click("Undo");
            Check(editor.Playing && duration.Text == "5", "undo duration");
            var angles = (CheckBox)editor.Root.FindName("Angles");
            angles.IsChecked = true;
            angles.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            Check(editor.Playing && editor.Scene.Angles && editor.Scene.Time == at, "show angles during playback");
            click("Undo");
            Check(editor.Playing && angles.IsChecked == false, "hide angles without pausing");
            var plots = (Button)editor.Root.FindName("Plots");
            plots.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var menu = plots.ContextMenu;
            Check(menu != null && menu.IsOpen, "plot menu opens");
            foreach (Channel c in new[] { Channel.Theta, Channel.Phi })
            {
                var item = menu.Items.OfType<MenuItem>().Single(m => (string)m.Header == PlotLayout.Title(c));
                Check(item.IsCheckable && !item.IsChecked && item.StaysOpenOnClick, "toggle " + c);
                item.IsChecked = true;
                item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Check(editor.Playing && !editor.Scene.Angles && editor.Scene.Plots.Contains(c), "live " + c + " plot");
            }
            Check(editor.Scene.Plots.SequenceEqual(new[] { Channel.Theta, Channel.Phi }), "both angle panels");
            menu.IsOpen = false;
            ((MenuItem)menu.Items[0]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            owner.UpdateLayout();
            Check(editor.Playing && editor.Scene.Plots.Count == 3 && ((Grid)editor.Root.FindName("Plot")).ActualHeight > 160, "XYZ preset keeps playing");
            editor.Seek(1);
            PlayFor(220);
            Check(editor.Playing && editor.Scene.Time > 1 && editor.Scene.Time < 3, "clock advances after live edits and seek");
            editor.Seek(editor.Scene.End - .1);
            PlayFor(230);
            Check(editor.Playing && editor.Scene.Time < 2, "loop crosses the end");
            click("Loop");
            PlayFor(160);
            Check(editor.Playing && !editor.Scene.Loop && editor.Scene.Time < 3, "turning off loop lets this pass finish");
            click("Loop");
            click("Play");
            Check(!editor.Playing, "explicit pause");
            click("Theme");
            CapturePopup(plots, "plots-dark", true);
            var themeButton = (Button)editor.Root.FindName("Theme");
            themeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var themeMenu = themeButton.ContextMenu;
            themeMenu.IsOpen = false;
            ((MenuItem)themeMenu.Items[3]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Check(editor.Scene.Minimal && editor.Scene.Dark, "choose Minimal Dark from menu");
            click("Undo");
            foreach (string id in new[] { "Sampling", "Trail", "Width", "Camera" })
                CapturePopup((Button)editor.Root.FindName(id), id.ToLowerInvariant() + "-dark", true);
            click("Theme");
            CapturePopup(plots, "plots-light", false);
            string csv = Path.GetFullPath("out/trial.csv");
            File.WriteAllText(csv, "time,x,y,z\n0,1,0,0\n.2,0,0,1\n.5,0,1,0\n");
            DialogCheck(owner, "Import trajectory", "import", true);
            editor.OpenFile(csv, false);
            Check(editor.Scene.Active.Data.Count == 3 && editor.Scene.Time == .5, "import dialog");
            Check(editor.Scene.Active.Sampling == Sampling.Linear && duration.Text == "0.5", "use CSV timing with XYZ interpolation");
            click("Theme");
            DialogCheck(owner, "Export figure", "export-dark", false);
            Check(!editor.Scene.Frame.Lab, "rotating before first export");
            editor.ExportFigure();
            Check(!editor.Scene.Frame.Lab && editor.Scene.Frame.Hz == .25, "export override leaves preview intact");
            Near(editor.Scene.PlaybackSeconds, .5, "export duration independent of preview");
            click("Loop");
            click("Play");
            PlayFor(200);
            Check(editor.Playing && editor.Scene.Time > 0 && editor.Scene.Time < .5, "play once advances");
            PlayFor(425);
            Check(!editor.Playing && editor.Scene.Time == .5, "stop at exact boundary with loop off");
            editor.Edit(f => { f.Dark = true; f.Orbit(); });
            string path = Path.GetFullPath("out/motion.gif");
            editor.RenderAnimation(new Animation(editor.Scene, 240, new FramePlan(MovieFormat.Gif, .5, 10), false, true), path);
            Check(File.ReadAllBytes(path).Last() == 0x3b, "animation worker");
            DialogCheck(owner, "Reload trajectory", "reload", true);
            editor.OpenFile(csv, true);
            Check(editor.Scene.Keys.Count == 5, "reload keeps camera track");
            click("Simulate");
            Check(editor.Scene.Layers.Count == 2 && editor.Scene.Active.Run != null, "simulation overlay on imported data");
            Action<string, int> choose = (key, i) => {
                click(key);
                var popup = ((Button)editor.Root.FindName(key)).ContextMenu;
                popup.IsOpen = false;
                ((MenuItem)popup.Items[i]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            };
            choose("Presets", 4);
            PlayFor(450);
            Check(editor.Scene.Active.Run.Members.Length == 41, "background ensemble completes");
            var original = editor.Scene.Active.Run;
            choose("Hamiltonian", 1);
            PlayFor(450);
            Check(editor.Scene.Active.Run.Sequence.PositiveHamiltonian, "legacy Hamiltonian choice");
            click("Undo");
            click("Lab");
            Check(editor.Scene.Frame.Lab && editor.Scene.Active.Run == original, "lab frame shares ensemble run");
            var wave = (WaveView)((Grid)editor.Root.FindName("WaveGrid")).Children[0];
            wave.Update(new Point(100, 2), false);
            wave.Update(new Point(184, 5), false);
            PlayFor(220);
            Check(editor.Scene.Active.Run == original && ((TextBlock)editor.Root.FindName("FinalValue")).Text.StartsWith("Preview"),
                "live preview isolated from saved result");
            wave.Update(new Point(227, 9), true);
            PlayFor(450);
            Check(!editor.Scene.Active.Run.Preview && editor.Scene.Active.Run != original &&
                editor.Scene.Active.Run.Members.Length == 41, "full ensemble after a drag");
            click("Undo");
            Check(editor.Scene.Active.Run == original, "one gesture one undo");
            choose("WaveTool", 2);
            Check(wave.Tool == PenTool.Pulse, "pulse tool");
            click("Pin");
            Check(editor.Scene.Active.PinFinal, "pin final magnetization");
            click("SwitchPanel");
            Check(((Grid)editor.Root.FindName("Plot")).Visibility == Visibility.Visible, "switch to synchronized plots");
            DialogCheck(owner, "Export figure", "simulation-export", false);
            editor.ExportFigure();
            Check(editor.Scene.Frame.Lab, "export override leaves the ensemble in lab view");
            DialogCheck(owner, "Spin ensemble", "ensemble-grid", true);
            click("Ensemble");
            PlayFor(700);
            Check(editor.Scene.Active.Run.Members.Length == 121, "apply grid in ensemble dialog");
            DialogCheck(owner, "Final response", "map-dialog", false);
            click("Response");
            choose("Plots", 1);
            Check(editor.Scene.Plots.SequenceEqual(Channels.Fields), "quick selection for control plots");
            click("SwitchPanel");
            double previousHz = editor.Scene.Frame.Hz;
            choose("Presets",5);
            PlayFor(450);
            Check(editor.Scene.Active.Run.Sequence.Duration==50e-6,"fast preset");
            Check(editor.Scene.Frame.Hz==previousHz,"short preset preserves shared carrier on overlays");
            click("Rotating");
            editor.Edit(f=>{
                var active = f.Active;
                f.Layers.Clear(); f.Layers.Add(active); f.Selected=0;
                f.Plots.Clear(); f.Keys.Clear(); f.Seek(f.Start); f.RunSeconds=1.8; f.Loop=false;
            });
            if (!editor.Playing) click("Play");
            PlayFor(100);
            double startDraw=editor.Scene.Time;
            wave.CaptureMouse();
            wave.Update(new Point(136,12),false);
            PlayFor(250);
            Check(editor.Playing && editor.Scene.Time>startDraw,"clock advances while drawing");
            wave.Update(new Point(250,21),true);
            wave.ReleaseMouseCapture();
            PlayFor(200);
            Check(editor.Playing,"no pause on release");
            var lastRun=editor.Scene.Active.Run;
            PlayFor(1800);
            Check(!editor.Playing && ((Button)editor.Root.FindName("Replay")).IsEnabled,"completed run available");
            click("Clear");
            var changed=editor.Scene.Active.Run;
            click("Replay");
            Check(editor.Playing && editor.Scene.Active.Run==lastRun && lastRun!=changed,"replay uses prior pulse");
            click("Replay");
            Check(editor.Scene.Active.Run==changed && !editor.Playing,"return to draft");
            click("Analyze");
            click("Analyze");
            Action<string,string> type=(id,value)=>{
                var box=(TextBox)editor.Root.FindName(id);
                box.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, Environment.TickCount, null, box)
                    { RoutedEvent = Keyboard.GotKeyboardFocusEvent });
                box.Text=value;
                box.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, Environment.TickCount, box, null)
                    { RoutedEvent = Keyboard.LostKeyboardFocusEvent });
            };
            type("RF","7.5 kHz");
            Near(editor.Scene.Active.Run.Sequence.XY,2*Math.PI*7500,"change calibration with SI suffix");
            type("Length","500 ns");
            Near(editor.Scene.Active.Run.Sequence.Duration,500e-9,"physical timing field accepts ns");
            choose("ControlUnits",2);
            Check(editor.Scene.Active.Run.Sequence.Hertz && !editor.Scene.Active.Run.Sequence.Normalized,"switch to Hz");
            choose("Shapes",1);
            Near(editor.Scene.Active.Run.Final(0).Z,-1,"apply raised cosine via UI");
            choose("Presets",6);
            Check(editor.Scene.Frame.Hz==1e7,"one-layer preset adjusts frequency");
            var beforeDrive=editor.Scene.Active.Run;
            DialogCheck(owner,"Drive settings","drive-settings",true);
            click("DriveSettings");
            PlayFor(500);
            var linear=editor.Scene.Active.Run;
            Check(editor.Scene.Frame.Hz==1e6 && linear.Sequence.Drive==DriveModel.Linear &&
                linear.Sequence.CarrierHz==1.1e6 && linear.Sequence.PhaseDegrees==15 && editor.Scene.Active.ComparingRwa,
                "activate full linear drive and dashed reference");
            click("Plots");
            var options=((Button)editor.Root.FindName("Plots")).ContextMenu;
            options.IsOpen=false;
            var angle=options.Items.OfType<MenuItem>().Single(m=>m.Header.ToString().Contains("RWA"));
            angle.IsChecked=true;
            angle.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Check(editor.Scene.Plots.Contains(Channel.RwaAngle),"select RWA plot");
            click("Lab");
            Check(editor.Scene.Active.Run==linear && editor.Scene.Frame.Lab,"display frame independent of model");
            type("LarmorHz","1.2 MHz");
            Check(editor.Scene.Active.Run!=linear && editor.Scene.Active.Run.LarmorHz==1.2e6,
                "frame panel recalculates physics when needed");
            for (int undo=0;undo<4;undo++) click("Undo");
            Check(editor.Scene.Active.Run==beforeDrive && editor.Scene.Frame.Hz==1e7 && !editor.Scene.Active.ShowRwa,
                "undo restores waveform, drive and Larmor together");
            choose("Presets",3);
            PlayFor(450);
            Check(editor.Scene.Active.Run.Sequence.IdealPi && editor.Scene.Active.Run.Value(.001).X>.9999999,
                "ideal spin echo preset");
            click("Undo");
            DialogCheck(owner,"Samples and transforms","sample-editor",false);
            click("Samples");
            DialogCheck(owner,"Pulse guide","pulse-guide",false);
            click("Guide");
            owner.Hide();
        }
    }
}

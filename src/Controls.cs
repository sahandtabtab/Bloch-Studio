using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Bloch
{
    sealed partial class Editor
    {
        static readonly string[] Trails = { "To playhead", "Full path", "Last 20% of duration", "Off" };
        static readonly string[] Modes = { "Hold samples", "Linear XYZ" };
        static readonly string[] Frames = { "Rotating frame", "Lab frame" };
        static readonly Channel[] Components = { Channel.X, Channel.Y, Channel.Z };
        static readonly double[] Weights = { .5, .75, 1, 1.25, 1.5, 2, 3 };
        static readonly string[] ColorNames = { "Blue", "Amber", "Violet", "Teal", "Rose", "Slate" };
        static readonly string[] Themes = { "Classic Light", "Classic Dark", "Minimal Light", "Minimal Dark" };
        readonly TextBlock[] values = new TextBlock[4];

        void Toggle(string id, Action<Figure, bool> change)
        {
            var box = Find<CheckBox>(id);
            box.Click += delegate { bool value = box.IsChecked == true; Edit(f => change(f, value)); };
        }

        void Field(string id, Action<Figure, string> update)
        {
            var box = Find<TextBox>(id);
            string original = null;
            box.GotKeyboardFocus += delegate { original = box.Text; box.SelectAll(); };
            box.KeyDown += (s, e) => {
                if (e.Key == Key.Escape) box.Text = original;
                if (e.Key == Key.Enter || e.Key == Key.Escape) { Root.Focus(); e.Handled = true; }
            };
            box.LostKeyboardFocus += delegate {
                var previous = original;
                original = null;
                if (updating || previous == null || box.Text == previous) return;
                var text = box.Text.Trim();
                box.Text = previous;
                Try(() => Edit(f => update(f, text)));
            };
        }

        static string Times(double n) { return Numbers.Short(n) + "×"; }

        void AttachControls()
        {
            foreach (var key in new[] { "Undo", "Redo", "Plus", "Minus", "Focus", "Play", "Prev", "Next", "Loop", "Duplicate", "Remove" })
                Ui.ButtonText(Button(key), key);
            foreach (var key in new[] { "Open", "Save", "Export", "Home", "Reload" }) Ui.ButtonText(Button(key), key, key);
            Ui.ButtonText(Button("Import"), "Plus", "Import");
            Click("About", About);
            Click("Open", Open);
            Click("Import", () => Import(false));
            Click("Reload", () => Import(true));
            Click("Save", Save);
            Click("Export", ExportFigure);
            Click("Theme", () => Ui.Options(Button("Theme"), Themes, Scene.Theme, i => {
                if (i != Scene.Theme) Edit(f => f.Theme = i);
            }));
            Click("Undo", () => Restore(undo, redo));
            Click("Redo", () => Restore(redo, undo));
            Click("Home", () => SetCamera(Camera.Home));
            Click("Top", () => SetCamera(new Camera(0, Math.PI / 2, Scene.View.Zoom)));
            Click("Side", () => SetCamera(new Camera(Math.PI / 2, 0, Scene.View.Zoom)));
            Click("Plus", () => Zoom(1.15));
            Click("Minus", () => Zoom(1 / 1.15));
            Click("Zoom", () => Zoom(0));
            Click("Focus", Present);
            Click("Camera", CameraOptions);
            Click("Play", Play);
            Click("Next", () => Step(1));
            Click("Prev", () => Step(-1));
            Click("Duplicate", () => Edit(f => {
                var copy = f.Active.Copy();
                copy.Name = copy.Name.Substring(0, Math.Min(95, copy.Name.Length)) + " copy";
                copy.Color = (copy.Color + 1) % 6;
                f.Layers.Add(copy);
                f.Selected = f.Layers.Count - 1;
            }));
            Click("Remove", () => Edit(f => {
                f.Layers.RemoveAt(f.Selected);
                f.Selected = Math.Min(f.Selected, f.Layers.Count - 1);
                if (!f.Layers.Any(l => l.Run != null)) f.Plots.RemoveAll(c => c.IsField() || c == Channel.RwaAngle);
            }));
            Click("Loop", () => Edit(f => f.Loop = !f.Loop));
            Field("Duration", (f, text) => f.RunSeconds = Quantity.Read(text, "s"));
            Click("Rotating", () => SwitchFrame(false));
            Click("Lab", () => SwitchFrame(true));
            Field("LarmorHz", (f, text) => f.Frame = new ReferenceFrame(f.Frame.Lab,
                Quantity.Read(text,"Hz",Quantity.UnitOf(Quantity.Format(f.Frame.Hz,"Hz",12),"Hz"))));
            Click("Plots", PlotOptions);
            Click("Trail", () => Ui.Options(Button("Trail"), Trails, (int)Scene.Active.Trail,
                i => Edit(f => f.Active.Trail = (Trail)i)));
            Click("Width", () => Ui.Options(Button("Width"), Weights.Select(Times).ToArray(), Array.IndexOf(Weights, Scene.Active.Width),
                i => Edit(f => f.Active.Width = Weights[i])));
            Click("Sampling", () => Ui.Options(Button("Sampling"), Modes, (int)Scene.Active.Sampling,
                i => Edit(f => f.Active.Sampling = (Sampling)i)));

            Toggle("Axes", (f, yes) => f.Axes = yes);
            Toggle("Labels", (f, yes) => f.Labels = yes);
            Toggle("Equator", (f, yes) => f.Equator = yes);
            Toggle("GridLines", (f, yes) => f.Grid = yes);
            Toggle("Projection", (f, yes) => f.Projection = yes);
            Toggle("Angles", (f, yes) => f.Angles = yes);
            Toggle("Arrow", (f, yes) => f.Active.Arrow = yes);
            Toggle("Tip", (f, yes) => f.Active.Tip = yes);
            Field("Name", (f, text) => f.Active.Name = text);
            Field("Scale", (f, text) => f.Active.Scale = Numbers.Read(text, "Scale"));
            Field("Offset", (f, text) => f.Active.Offset = Numbers.Read(text, "Offset"));

            for (int i = 0; i < values.Length; i++)
            {
                var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
                string[] names = { "X", "Y", "Z", "|M|" };
                var label = new TextBlock { Text = names[i], FontStyle = FontStyles.Italic };
                row.Children.Add(label);
                values[i] = new TextBlock { HorizontalAlignment = HorizontalAlignment.Right, FontFamily = new FontFamily("Cambria") };
                row.Children.Add(values[i]);
                Find<StackPanel>("Readouts").Children.Add(row);
            }
        }

        void PlotOptions()
        {
            var menu = Ui.Menu(Button("Plots"));
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Top;
            var xyz = new MenuItem { Header = "Show X, Y and Z" };
            xyz.Click += delegate { if (Editing) curves = false; Edit(f => { f.Plots.Clear(); f.Plots.AddRange(Components); }); };
            menu.Items.Add(xyz);
            bool simulated = Scene.Layers.Any(l => l.Run != null);
            if (simulated)
            {
                var controls = new MenuItem { Header = "Show all three controls" };
                controls.Click += delegate {
                    if (Editing) curves = false;
                    Edit(f => { f.Plots.Clear(); f.Plots.AddRange(Channels.Fields); });
                };
                menu.Items.Add(controls);
            }
            menu.Items.Add(new Separator());
            foreach (var channel in Components.Concat(new[] {
                Channel.XYZ, Channel.Length, Channel.Theta, Channel.Phi, Channel.Separation, Channel.Angle })
                .Concat(Scene.Plots.Contains(Channel.RwaAngle) || Scene.Layers.Any(l => l.Run != null && l.Run.Rwa != null) ?
                    new[] { Channel.RwaAngle } : new Channel[0])
                .Concat(simulated ? Channels.Fields : new Channel[0]))
            {
                if (channel == Channel.Bx) menu.Items.Add(new Separator());
                var item = new MenuItem { Header = PlotLayout.Title(channel, Scene.Frame.Lab), IsCheckable = true, StaysOpenOnClick = true,
                    IsChecked = Scene.Plots.Contains(channel) };
                if (channel.IsDirection()) item.FontFamily = Find<CheckBox>("Angles").FontFamily;
                if (channel == Channel.RwaAngle) item.ToolTip = "Angle between each linear trajectory and its RWA prediction in degrees";
                if (channel.IsComparison()) item.ToolTip = "Compare the first two visible trajectories";
                if (channel.IsField()) item.ToolTip = Scene.Frame.Lab ?
                    "Nominal lab field in rad/s, including the longitudinal bias" :
                    "Calibrated nominal field in rad/s, before ensemble variations";
                item.Click += delegate {
                    if (Editing) curves = false;
                    Edit(f => {
                        if (item.IsChecked) f.Plots.Add(channel);
                        else f.Plots.Remove(channel);
                    });
                    item.IsChecked = Scene.Plots.Contains(channel);
                };
                menu.Items.Add(item);
            }
            menu.Items.Add(new Separator());
            var clear = new MenuItem { Header = "Hide all plots" };
            clear.Click += delegate { if (Scene.Plots.Count > 0) Edit(f => f.Plots.Clear()); };
            menu.Items.Add(clear);
            if (Editing)
            {
                var wave = new MenuItem { Header = "Edit waveforms", IsChecked = curves };
                wave.Click += delegate { curves = true; Refresh(); };
                menu.Items.Add(wave);
            }
            Button("Plots").ContextMenu = menu;
            menu.Closed += delegate { Button("Plots").ContextMenu = null; };
            menu.IsOpen = true;
        }

        void SwitchFrame(bool lab)
        {
            if (lab != Scene.Frame.Lab)
                Edit(f => f.Frame = new ReferenceFrame(lab, f.Frame.Hz));
        }

        void RefreshFrame()
        {
            var frame = Scene.Frame;
            foreach (string name in new[] { "Rotating", "Lab" })
            {
                bool active = frame.Lab == (name == "Lab");
                var button = Button(name);
                button.BorderBrush = Palette.Brush(active ? palette.Accent : palette.Rule);
                button.Background = Palette.Brush(active ? palette.Hover : palette.Panel);
                button.Foreground = Palette.Brush(active ? palette.Accent : palette.Ink);
            }
            Find<DockPanel>("FrequencyRow").Visibility = Shown(frame.Lab);
            Find<TextBox>("LarmorHz").Text = Quantity.Format(frame.Hz,"Hz",12);
            Text("FrameWarning").Text = frame.Nearby(Scene.Active.Run) ?
                "Dense path · showing nearby turns. Increase playback duration to resolve fast motion." :
                "Fast precession. Increase playback duration to resolve each turn.";
            var run = Scene.Active.Run;
            bool fast = run != null && run.Sequence.Modulation(frame.Hz,frame.Lab)*run.Sequence.Duration > Scene.PlaybackSeconds * 6;
            if (fast && !frame.Lab) Text("FrameWarning").Text = "Fast modulation. Increase playback duration to resolve the oscillations.";
            Text("FrameWarning").Visibility = Shown(fast || (frame.Moving && Scene.Duration * Math.Abs(frame.Hz) > Scene.PlaybackSeconds * 6));
        }

        void Refresh()
        {
            updating = true;
            if (palette == null || palette.Dark != Scene.Dark || palette.Minimal != Scene.Minimal)
            {
                palette = new Palette(Scene);
                Ui.Apply(Root, palette);
                Find<Border>("TopBar").BorderThickness = new Thickness(0, 0, 0, Scene.Minimal ? 0 : 1);
                foreach (string side in new[] { "Left", "Right" })
                    Find<Border>(side).BorderThickness = Scene.Minimal ? new Thickness(0) :
                        (side == "Left" ? new Thickness(0, 0, 1, 0) : new Thickness(1, 0, 0, 0));
            }
            var l = Scene.Active;
            RefreshFrame();
            RefreshSimulation();
            Text("Title").Text = Scene.Demo ? "Trajectory comparison" : fileName;
            Button("Undo").IsEnabled = undo.Count > 0 && draftBeforeReplay == null;
            Button("Redo").IsEnabled = redo.Count > 0 && draftBeforeReplay == null;
            Button("Remove").IsEnabled = Scene.Layers.Count > 1;
            Button("Reload").IsEnabled = Button("Sampling").IsEnabled = l.Run == null;
            Button("Import").IsEnabled = Scene.Demo || Scene.Layers.Count < Figure.MaxLayers;
            Button("Duplicate").IsEnabled = Scene.Layers.Count < Figure.MaxLayers;
            Button("Camera").IsEnabled = Button("Play").IsEnabled = Button("Prev").IsEnabled = Button("Next").IsEnabled = Scene.Duration > 0;
            CameraButton();
            Ui.SelectText(Button("Theme"), Themes[Scene.Theme]);
            Button("Loop").Foreground = Palette.Brush(Scene.Loop ? palette.Accent : palette.Muted);
            Button("Loop").Background = Palette.Brush(Scene.Loop ? palette.Hover : palette.Panel);
            Ui.SelectText(Button("Trail"), Trails[(int)l.Trail]);
            Ui.SelectText(Button("Width"), Times(l.Width));
            Ui.SelectText(Button("Sampling"), l.Run == null ? Modes[(int)l.Sampling] : "Spin evolution");
            var duration = Find<TextBox>("Duration");
            duration.IsEnabled = Scene.Duration > 0 && draftBeforeReplay == null;
            duration.Text = Scene.Duration > 0 ? Numbers.Exact(Scene.PlaybackSeconds) : "—";
            SizeTimeline();
            Ui.SelectText(Button("Plots"), Scene.Plots.Count == 0 ? "Plots" : "Plots · " + Scene.Plots.Count);
            Button("Plots").Foreground = Palette.Brush(Scene.Plots.Count == 0 ? palette.Ink : palette.Accent);
            Find<TextBox>("Name").Text = l.Name;
            Find<TextBox>("Scale").Text = Numbers.Exact(l.Scale);
            Find<TextBox>("Offset").Text = Numbers.Exact(l.Offset);
            Find<CheckBox>("Axes").IsChecked = Scene.Axes;
            Find<CheckBox>("Labels").IsEnabled = Scene.Axes;
            Find<CheckBox>("Labels").IsChecked = Scene.Labels;
            Find<CheckBox>("Equator").IsChecked = Scene.Equator;
            Find<CheckBox>("GridLines").IsChecked = Scene.Grid;
            Find<CheckBox>("Projection").IsChecked = Scene.Projection;
            Find<CheckBox>("Angles").IsChecked = Scene.Angles;
            Find<CheckBox>("Arrow").IsChecked = l.Arrow;
            Find<CheckBox>("Tip").IsChecked = l.Tip;
            Find<Border>("DemoNote").Visibility = Scene.Demo ? Visibility.Visible : Visibility.Collapsed;
            Button("Zoom").Content = ZoomLabel(Scene.View);
            LayerList();
            Appearance();
            Text("ReadName").Text = l.Name;
            Text("ReadName").Foreground = Palette.Brush(palette.Colors[l.Color]);
            sphere.Figure = plot.Figure = Scene;
            plot.Refresh();
            Frame();
            updating = false;
        }

        void Frame()
        {
            if (waves.Drawing && Playing && sphere.Figure != Scene)
            {
                sphere.Figure.Time = Scene.Time;
                sphere.Figure.View = Scene.View;
            }
            sphere.DrawFrame();
            if (Editing && analysis && !presentation) historyPlot.DrawFrame();
            if (!presentation)
            {
                if (ShowWaves) waves.DrawFrame();
                else plot.DrawFrame();
            }
            // Text updates trigger a full layout pass. Keep the geometry at display cadence.
            if (watch.IsRunning && !updating && (presentation || watch.ElapsedMilliseconds - lastText < 80)) return;
            lastText = watch.ElapsedMilliseconds;
            UpdateReadouts();
        }

        void UpdateReadouts()
        {
            if (Editing) PulseReadout(sphere.Figure);
            if (Editing && waves.Drawing && sphere.Figure != Scene) return;
            if (Scene.Keys.Count > 0)
            {
                var zoom = Button("Zoom");
                string label = ZoomLabel(Scene.View);
                if (zoom.Content as string != label) zoom.Content = label;
            }
            var l = Scene.Active;
            var v = Scene.Frame.Value(l, Scene.Time);
            double[] components = { v.X, v.Y, v.Z, v.Length };
            for (int i = 0; i < values.Length; i++)
            {
                double size = Math.Abs(components[i]);
                values[i].Text = size > 0 && (size < .0001 || size >= 10000) ? Numbers.Short(components[i]) :
                    components[i].ToString("0.0000", Numbers.Invariant);
            }
            double local = l.Local(Scene.Time);
            int at = l.Data.Index(local);
            bool exact = l.Data.Time(at) + l.Offset == Scene.Time;
            Text("Index").Text = exact ? "Sample " + (at + 1) + " of " + l.Data.Count :
                l.Sampling == Sampling.Linear && Scene.Time > l.Start && Scene.Time < l.End ? "Interpolated · XYZ" :
                "Holding sample " + (at + 1) + " of " + l.Data.Count;
            if (l.Run != null) Text("Index").Text = "Spin evolution · " + (at + 1) + " / " + l.Data.Count;
            string time = Scene.Duration < .1 || Scene.Duration > 1000 ? Numbers.Short(Scene.Time) :
                Scene.Time.ToString("0.00", Numbers.Invariant);
            int displayUnit = Editing ? unit : Scene.Duration < .0001 ? 2 : Scene.Duration < .1 ? 1 : 0;
            Text("Time").Text = Editing || Scene.Layers.Any(item => item.Run != null) ?
                "t = " + Numbers.Short(Scene.Time / Seconds[displayUnit]) + " " + Units[displayUnit] : "t = " + time + " s";
            if (l.Run != null && l.Run.Rwa != null && Scene.Plots.Contains(Channel.RwaAngle))
            {
                double error = l.Run.RwaAngle(local);
                Text("Index").Text += "\nRWA angle  " + (double.IsNaN(error) ? "undefined" : Numbers.Short(error)+"°");
            }
            if (Scene.Plots.Any(c => c.IsComparison()))
            {
                var pair = Scene.Layers.Where(x => x.Visible).Take(2).ToArray();
                if (pair.Length == 2)
                {
                    foreach (var channel in Scene.Plots.Where(c => c.IsComparison()))
                    {
                        double value = Figure.Measure(channel, Scene.Frame.Value(pair[0], Scene.Time), Scene.Frame.Value(pair[1], Scene.Time));
                        Text("Index").Text += "\n" + (channel == Channel.Angle ? "Angle" : "Separation") + "  " +
                            (double.IsNaN(value) ? "undefined" : Numbers.Short(value) + (channel == Channel.Angle ? "°" : ""));
                    }
                    Button("Plots").ToolTip = "Comparing " + pair[0].Name + " and " + pair[1].Name;
                }
                else Button("Plots").ToolTip = "Show two trajectories to compare";
            }
            else Button("Plots").ToolTip = "Choose synchronized plots";
        }

        void LayerList()
        {
            var list = Find<StackPanel>("LayerList");
            var legend = Find<Panel>("Legend");
            list.Children.Clear();
            legend.Children.Clear();
            foreach (var layer in Scene.Layers)
            {
                var color = Palette.Brush(palette.Colors[layer.VectorColor]);
                bool selected = Scene.Active == layer;
                var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
                var eye = new Button { Padding = new Thickness(7, 4, 7, 4), ToolTip = layer.Visible ? "Hide" : "Show",
                    Foreground = Palette.Brush(layer.Visible ? palette.Ink : palette.Muted) };
                Ui.ButtonText(eye, layer.Visible ? "Visible" : "Hidden");
                int index = Scene.Layers.IndexOf(layer);
                eye.Click += delegate { Edit(f => f.Layers[index].Visible = !layer.Visible); };
                DockPanel.SetDock(eye, Dock.Right);
                row.Children.Add(eye);
                var names = new StackPanel { Opacity = layer.Visible ? 1 : .55 };
                names.Children.Add(new TextBlock { Text = layer.Name, Foreground = color,
                    FontWeight = FontWeights.Bold, TextTrimming = TextTrimming.CharacterEllipsis });
                names.Children.Add(new TextBlock { Text = layer.Run == null ? layer.Data.Count + (layer.Data.Count == 1 ? " sample" : " samples") :
                    layer.Run.Sequence.Probe==0 ? "Unitary probes" :
                    layer.Run.Members.Length == 1 ? "Simulated spin" : layer.Run.Members.Length + " spins · mean",
                    FontSize = 14, Foreground = Palette.Brush(palette.Muted), Margin = new Thickness(0, 2, 0, 0) });
                var select = new Button { Content = names, HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    Padding = new Thickness(10, 6, 2, 6), ToolTip = layer.Name };
                select.Click += delegate { Scene.Selected = index; Refresh(); };
                row.Children.Add(select);
                var box = new Border { Child = row, CornerRadius = new CornerRadius(5), Margin = new Thickness(0, 1, 0, 1) };
                if (selected) box.Background = Palette.Brush(palette.Hover);
                list.Children.Add(box);
                if (!layer.Visible) continue;
                var sample = new StackPanel { Orientation = Orientation.Horizontal };
                var symbol = new Grid { Width = 26, Height = 14, VerticalAlignment = VerticalAlignment.Center };
                if (layer.Stroke == Stroke.Points)
                {
                    foreach (int x in new[] { 0, 10, 20 })
                        symbol.Children.Add(new Ellipse { Fill = color, Width = 5.5, Height = 5.5,
                            HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(x, 0, 0, 0) });
                }
                else
                {
                    var line = new Line { Stroke = color, StrokeThickness = 2.4, X2 = 26, Y1 = 7, Y2 = 7 };
                    if (layer.Stroke == Stroke.Dashed) line.StrokeDashArray = new DoubleCollection { 3, 2 };
                    symbol.Children.Add(line);
                }
                sample.Children.Add(symbol);
                sample.Children.Add(new TextBlock { Text = layer.Name, MaxWidth = 125, TextTrimming = TextTrimming.CharacterEllipsis,
                    FontSize = 15, Margin = new Thickness(8, 0, 0, 0) });
                if (layer.Run != null && layer.Run.Members.Length > 1 && layer.Members != SpinStyle.Mean)
                {
                    bool gain = layer.Gradient == Gradient.Amplitude;
                    var values = layer.Run.Members.Select(m => gain ? m.X : m.Y);
                    if (values.Min() != values.Max())
                    {
                        sample.Children.Add(new TextBlock { Text = Numbers.Short(values.Min()), FontSize = 13,
                            Foreground = Palette.Brush(palette.Muted), Margin = new Thickness(18,1,5,0) });
                        var bar = new LinearGradientBrush(Palette.Rgb(palette.Ramp(0)), Palette.Rgb(palette.Ramp(1)), 0);
                        bar.GradientStops.Add(new GradientStop(Palette.Rgb(palette.Ramp(.5)), .5));
                        sample.Children.Add(new Rectangle { Fill = bar, Width = 60, Height = 6, VerticalAlignment = VerticalAlignment.Center });
                        sample.Children.Add(new TextBlock { Text = Numbers.Short(values.Max()) + (gain ? " RF gain" : " rad/s"),
                            FontSize = 13, Foreground = Palette.Brush(palette.Muted), Margin = new Thickness(5,1,0,0) });
                    }
                }
                if (layer.Run != null && layer.Run.Sequence.Probe==0)
                    for (int i=0;i<3;i++) sample.Children.Add(new TextBlock {Text="+"+"ZXY"[i],
                        FontSize=14,Foreground=Palette.Brush(palette.Colors[(layer.Color+i)%6]),Margin=new Thickness(10,0,0,0)});
                if (layer.ComparingRwa)
                {
                    var gold = Palette.Brush(palette.Polar);
                    sample.Children.Add(new Line { X2=22, Y1=6, Y2=6, Stroke=gold, StrokeThickness=2,
                        StrokeDashArray=new DoubleCollection { 3,2 }, Margin=new Thickness(13,0,5,0), VerticalAlignment=VerticalAlignment.Center });
                    sample.Children.Add(new TextBlock { Text="RWA", FontSize=14, Foreground=gold });
                }
                if (layer.FieldArrow) sample.Children.Add(new TextBlock {Text="Field", FontSize=14,
                    Foreground=Palette.Brush(palette.Colors[layer.Color==4 ? 2 : 4]),Margin=new Thickness(12,0,0,0)});
                var legendButton = new Button { Content = sample, Padding = new Thickness(10, 3, 10, 3), ToolTip = layer.Name };
                legendButton.Click += delegate { Scene.Selected = index; Refresh(); };
                legend.Children.Add(legendButton);
            }
        }

        void Appearance()
        {
            var colors = Find<Panel>("Colors");
            colors.Children.Clear();
            for (int i = 0; i < palette.Colors.Length; i++)
            {
                int choice = i;
                var dot = new Grid { Width = 26, Height = 26 };
                var fill = Palette.Brush(palette.Colors[i]);
                dot.Children.Add(new Ellipse { Width = 18, Height = 18, Fill = fill });
                if (Scene.Active.Color == i) dot.Children.Add(new Ellipse { Stroke = fill, StrokeThickness = 1.4 });
                var button = new Button { Content = dot, ToolTip = Scene.Minimal ? "Tone " + (i + 1) : ColorNames[i],
                    Padding = new Thickness(0) };
                button.Click += delegate { Edit(f => f.Active.Color = choice); };
                colors.Children.Add(button);
            }
            var strokes = Find<Panel>("Strokes");
            strokes.Children.Clear();
            foreach (Stroke type in Enum.GetValues(typeof(Stroke)))
            {
                bool active = type == Scene.Active.Stroke;
                var button = new Button { Content = type.ToString(), FontSize = 15, Padding = new Thickness(0, 5, 0, 5),
                    Margin = new Thickness(1, 0, 1, 0), BorderBrush = Palette.Brush(active ? palette.Accent : palette.Rule),
                    Background = Palette.Brush(active ? palette.Hover : palette.Panel),
                    Foreground = Palette.Brush(active ? palette.Accent : palette.Ink) };
                button.Click += delegate { Edit(f => f.Active.Stroke = type); };
                strokes.Children.Add(button);
            }
        }
    }
}

using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using V = System.Windows.Media.Media3D.Vector3D;

namespace Bloch
{
    sealed partial class Editor
    {
        static readonly string[] ToolNames = { "Draw", "Line", "Pulse", "Point", "Erase", "Scrub" };
        static readonly string[] Presets = { "Blank", "(π)ₓ pulse", "Fan out", "Spin echo · Ideal",
            "Spin echo · Finite", "10 kHz inversion", "Raised cosine" };
        static readonly string[] Units = { "s", "ms", "µs", "ns" };
        static readonly double[] Seconds = { 1, .001, 1e-6, 1e-9 };
        static readonly string[] InputUnits = { "Normalized", "Absolute · rad/s", "Direct · Hz" };
        static readonly string[] Between = { "Hold field", "Linear field" };
        static readonly string[] Hamiltonians = { "H = −b · σ / 2", "H = +b · σ / 2  (legacy)" };
        static readonly string[] MemberStyles = { "Vectors and mean", "Tips and mean", "Mean only", "Fan and mean" };
        static readonly string[] Gradients = { "Color by offset", "Color by RF gain" };
        static readonly string[] Sweeps = { "Single spin", "RF amplitude", "Offset", "RF × offset grid", "Custom CSV", "RF + offset samples" };

        readonly WaveView waves = new WaveView();
        bool designing, curves = true, computing;
        int unit = 1;
        double lastDuration;
        CancellationTokenSource pending;
        bool Editing { get { return designing && Scene.Active.Run != null; } }
        bool ShowWaves { get { return Editing && curves; } }
        Sequence Current { get { return Scene.Active.Run.Sequence; } }

        void SetMode()
        {
            if (Editing) { designing = false; Refresh(); return; }
            if (Scene.Active.Run == null)
            {
                int index = Scene.Layers.FindIndex(l => l.Run != null);
                if (index >= 0) Scene.Selected = index;
                else
                {
                    if (!Scene.Demo && Scene.Layers.Count >= Figure.MaxLayers)
                        throw new InvalidDataException("Remove a trajectory before adding a simulation.");
                    var layer = new Layer { Name = "Control sequence", Forecast = true, Color = Scene.Demo ? 0 : Scene.Layers.Count % 6 };
                    layer.SetRun(new SpinRun(Sequence.Example(1)));
                    var recovered = Scene.Demo ? RecoverDraft() : null;
                    if (recovered != null) layer = recovered.Active;
                    designing = curves = true;
                    Edit(f => {
                        if (f.Demo)
                        {
                            f.Layers.Clear(); f.Keys.Clear(); f.Demo = false; f.Ease = true;
                            if (recovered != null) f.Frame = recovered.Frame;
                            else if (!f.Frame.Lab && f.Frame.Hz == 1) f.Frame = new ReferenceFrame(false, ReferenceFrame.DefaultHz);
                        }
                        f.Selected = f.Layers.Count;
                        f.Layers.Add(layer);
                        if (f.Layers.Count == 1 || !f.RunSeconds.HasValue) f.RunSeconds = 5;
                        f.Seek(Playing ? layer.Start : recovered == null ? .0005 : recovered.Time);
                    });
                    return;
                }
            }
            designing = curves = true;
            if (!Scene.Active.Visible) Edit(f => f.Active.Visible = true);
            else Refresh();
        }

        void ControlField(string name, Action<Sequence, double> apply)
        {
            var box = Find<TextBox>(name);
            string original = null;
            box.GotKeyboardFocus += delegate { original = box.Text; box.SelectAll(); };
            box.KeyDown += (sender, e) => {
                if (e.Key == System.Windows.Input.Key.Escape) box.Text = original;
                if (e.Key == System.Windows.Input.Key.Enter || e.Key == System.Windows.Input.Key.Escape)
                { Root.Focus(); e.Handled = true; }
            };
            box.LostKeyboardFocus += delegate {
                var previous = original;
                original = null;
                if (updating || !Editing || previous == null || box.Text == previous) return;
                var input = box.Text.Trim();
                box.Text = previous;
                Try(() => Modify(s => {
                    double value;
                    if (name == "RF" || name == "ZRate" || name == "YRate" || name == "Detune")
                        value = Quantity.Angular(input, previous);
                    else if (name == "DrawRange" && !s.Normalized) value = Quantity.Angular(input,previous);
                    else if (name == "Length") value = Quantity.Read(input,"s",Seconds[unit]);
                    else value = ParseRate(input,name);
                    apply(s,value);
                }));
            };
        }

        internal static double ParseRate(string text, string name)
        {
            string value = text.Replace(" ", "").Replace("π", "pi").ToLowerInvariant();
            if (value.StartsWith("2*pi*")) return 2 * Math.PI * Numbers.Read(value.Substring(5), name);
            if (value.StartsWith("2pi*")) return 2 * Math.PI * Numbers.Read(value.Substring(4), name);
            return Numbers.Read(text, name);
        }

        void Menu(string name, string[] choices, Func<int> selected, Action<int> action)
        {
            Click(name, () => Ui.Options(Button(name), choices, selected(), i => Try(() => action(i))));
        }

        void AttachSimulator()
        {
            Find<Grid>("WaveGrid").Children.Add(waves);
            AttachPulseTools();
            waves.Seek = Seek;
            waves.CanPreview = () => pending == null;
            waves.Invalid = ex => Try(() => { throw new InvalidDataException(ex.Message); });
            waves.Status = text => Text("WaveStatus").Text = text;
            waves.Cancel = CancelPreview;
            waves.Changed = (track, at, final) => {
                var s = Current.Copy();
                s.Input = track;
                Submit(s, !final, at);
            };
            if (window != null) window.Closed += delegate { if (pending != null) pending.Cancel(); };
            Click("Simulate", SetMode);
            Click("DriveSettings", DriveSettings);
            Click("EditControls", SetMode);
            Click("SwitchPanel", () => { curves = !curves; Refresh(); });
            Menu("Presets", Presets, () => -1, i => {
                curves = true;
                Sequence s = i < 3 ? Sequence.Example(i) : i == 3 ? Sequence.IdealEcho() :
                    i == 4 ? Sequence.Example(3) : Sequence.Inversion(i == 6);
                Submit(s,false,i == 3 || i == 4 ? .00038 : s.Duration/2,
                    Scene.Layers.Count == 1 ? (double?)ReferenceFrame.DefaultHz : null, false);
            });
            Menu("ClockUnit", Units, () => unit, i => { unit = i; Refresh(); });
            Menu("WaveTool", ToolNames, () => (int)waves.Tool, i => { waves.Tool = (PenTool)i; Refresh(); });
            Menu("ControlMode", Between, () => (int)Current.Mode, i => Modify(s => s.Mode = (Sampling)i));
            Menu("Hamiltonian", Hamiltonians, () => Current.PositiveHamiltonian ? 1 : 0,
                i => Modify(s => s.PositiveHamiltonian = i == 1));
            Menu("ControlUnits", InputUnits, () => UnitIndex(Current), i => Modify(s => {
                s.ConvertUnits(i == 0);
                s.Hertz = i == 2;
            }));
            Menu("SpinStyle", MemberStyles, () => (int)Scene.Active.Members, i => Edit(f => f.Active.Members = (SpinStyle)i));
            Menu("SpinColor", Gradients, () => (int)Scene.Active.Gradient, i => Edit(f => f.Active.Gradient = (Gradient)i));
            Find<CheckBox>("LinkZ").Click += delegate { Try(() => Modify(s => {
                s.Recalibrate(q => {
                    if (q.Linked) q.Z = q.XY;
                    q.Linked = !q.Linked;
                });
            })); };
            Find<CheckBox>("Snap").Click += delegate { waves.Snap = Find<CheckBox>("Snap").IsChecked == true; Refresh(); };
            Button("Clear").ToolTip = "Click a row label to select it, then clear that waveform";
            Click("Pin", () => Edit(f => f.Active.PinFinal = !f.Active.PinFinal));
            foreach (string key in new[] { "Clear", "Smooth" })
                Click(key, () => Modify(s => s.Input = WaveStroke.Process(s.Input, waves.Row, key == "Smooth")));
            ControlField("Length", (s, x) => s.Input = WaveStroke.Resize(s, x, s.Input.Count, false));
            ControlField("RF", (s, x) => s.Recalibrate(q=>q.XY=x));
            ControlField("YRate", (s, x) => s.Recalibrate(q=>q.Y=x));
            ControlField("ZRate", (s, x) => s.Recalibrate(q=>q.Z=x));
            ControlField("Detune", (s, x) => s.Detuning = x);
            ControlField("InitX", (s, x) => s.Initial.X = x);
            ControlField("InitY", (s, x) => s.Initial.Y = x);
            ControlField("InitZ", (s, x) => s.Initial.Z = x);
            ControlField("DrawRange", (s, x) => {
                Numbers.Range(x, 1e-15, 1e12, "Range");
                s.Limit = x;
                s.ExpandRange();
            });
            Click("Resample", ResizeControls);
            Click("LoadWaves", LoadControls);
            Click("SaveWaves", SaveControls);
            Click("Ensemble", () => ChooseEnsemble());
            Click("Response", ShowResponse);
        }

        void Modify(Action<Sequence> change)
        {
            var s = Current.Copy();
            change(s);
            Submit(s, false, null);
        }

        void CancelPreview()
        {
            if (computing) return;
            if (pending != null) { pending.Cancel(); pending = null; }
            sphere.Figure = Scene;
            if (Editing) { SetAnalysis(Scene); UpdateReadouts(); }
            sphere.DrawFrame();
            Text("WaveStatus").Text = "";
            if (Editing) ShowFinal(Scene.Active.Run);
        }

        // A preview never enters Scene, the undo stack, a saved project or an export.
        void Submit(Sequence s, bool preview, double? at, double? frequency = null, bool? showRwa = null)
        {
            if (computing || (preview && pending != null)) return;
            var previous = Scene.Active.Run;
            double hz = frequency ?? Scene.Frame.Hz;
            int layerIndex = Scene.Selected;
            int inspecting = Scene.Active.Inspect;
            if (pending != null) pending.Cancel();
            var job = pending = new CancellationTokenSource();
            if (!preview) SetBusy(true);
            Action<SpinRun, Exception> finish = (run, error) => {
                bool current = pending == job && !job.IsCancellationRequested && Editing &&
                    Scene.Selected == layerIndex && Scene.Active.Run == previous;
                if (pending == job) pending = null;
                job.Dispose();
                if (!preview) SetBusy(false);
                if (!current) return;
                if (preview) waves.FlushPending();
                if (error != null)
                {
                    if (preview) { Text("WaveStatus").Text = "Preview unavailable"; return; }
                    Refresh();
                    Try(() => { throw new InvalidDataException(error.Message); });
                    return;
                }
                if (preview)
                {
                    var draft = Scene.Copy();
                    draft.Active.SetRun(run);
                    draft.Time = Playing ? Scene.Time : at.Value + draft.Active.Offset;
                    sphere.Figure = draft;
                    sphere.DrawFrame();
                    SetAnalysis(draft);
                    PulseReadout(draft);
                    waves.DrawFrame();
                    ShowFinal(run);
                    return;
                }
                Try(() => Edit(f => {
                    var l = f.Active;
                    double u = (l.Local(f.Time) - l.Data.Start) / previous.Sequence.Duration;
                    l.SetRun(run);
                    if (frequency.HasValue) f.Frame = new ReferenceFrame(f.Frame.Lab,hz);
                    if (showRwa.HasValue) l.ShowRwa = showRwa.Value;
                    if (s.Duration != previous.Sequence.Duration) unit = TimeUnit(s.Duration);
                    if (s.Sweep != previous.Sequence.Sweep)
                        l.Gradient = s.Sweep == Sweep.Rabi ? Gradient.Amplitude : Gradient.Offset;
                    if (at.HasValue && !Playing) f.Seek(at.Value + l.Offset);
                    else if (s.Duration != previous.Sequence.Duration || previous.Mean.Start != l.Data.Start)
                        f.Seek(l.Start + u * s.Duration);
                }));
            };
            Action compute = () => {
                SpinRun run = null;
                Exception failure = null;
                try { run = new SpinRun(s, previous, preview, job.Token, inspecting, hz); }
                catch (Exception ex) { failure = ex; }
                if (Root.Dispatcher.CheckAccess()) finish(run, failure);
                else Root.Dispatcher.BeginInvoke(new Action(() => finish(run, failure)));
            };
            if (window == null || (!preview && !s.FrequencyDependent && s.Input.Count <= 2000 && s.Sweep == Sweep.Single)) compute();
            else Task.Run(compute);
        }

        void SetBusy(bool busy)
        {
            computing = busy;
            Text("WaveStatus").Text = busy ? "Calculating…" : "";
            Find<Grid>("WaveGrid").IsHitTestVisible = !busy;
            Button("Replay").IsEnabled = !busy && completed != null;
            Find<ScrollViewer>("SimulationPane").IsEnabled = !busy;
            Button("Save").IsEnabled = Button("Export").IsEnabled = !busy;
        }

        void ShowFinal(SpinRun run)
        {
            V v = Scene.Frame.At(run.Mean.At(run.Mean.Count - 1), run.Mean.End);
            Text("FinalValue").Text = (run.Preview ? "Preview" : "Final") + (run.Members.Length == 1 ? " M" : " mean") +
                "   (" + string.Join(", ", new[] { v.X, v.Y, v.Z }.Select(x => x.ToString("0.###", Numbers.Invariant))) + ")";
        }

        static Visibility Shown(bool yes) { return yes ? Visibility.Visible : Visibility.Collapsed; }

        void RefreshSimulation()
        {
            if (Scene.Active.Run == null) designing = false;
            if (Editing && lastDuration != Current.Duration)
            {
                lastDuration = Current.Duration;
                unit = TimeUnit(lastDuration);
            }
            Ui.ButtonText(Button("Simulate"), Editing ? "Figure" : "Simulate", Editing ? "Visualize" : "Simulate");
            Button("Simulate").ToolTip = Editing ? "Return to the figure, keeping simulated data" : "Create or edit a control sequence";
            Button("Simulate").Foreground = Palette.Brush(Editing ? palette.Accent : palette.Ink);
            Find<ScrollViewer>("PropertiesPane").Visibility = Shown(!Editing);
            Find<ScrollViewer>("SimulationPane").Visibility = Shown(Editing);
            Find<DockPanel>("WavePanel").Visibility = Shown(ShowWaves);
            Find<Grid>("Plot").Visibility = Shown(!ShowWaves);
            Button("EditControls").Visibility = Shown(Scene.Active.Run != null);
            Ui.ButtonText(Button("EditControls"), "Simulate", "Edit controls");
            RefreshPulseTools();
            waves.Set(ShowWaves ? Scene : null, Seconds[unit], Units[unit]);
            waves.ToolTip = "Edit the carrier quadratures and Z envelope. Field plots show the applied field in the selected frame.";
            if (!Editing) return;
            SpinRun run = Scene.Active.Run;
            var s = run.Sequence;
            Button("DriveSettings").Content = "Drive settings  ·  " + DriveNames[(int)s.Drive] + (s.IdealPi ? " + πₓ" : "") + "…";
            Ui.SelectText(Button("Presets"), "Presets");
            Ui.SelectText(Button("ClockUnit"), Units[unit]);
            Ui.SelectText(Button("ControlMode"), Between[(int)s.Mode]);
            Ui.SelectText(Button("Hamiltonian"), Hamiltonians[s.PositiveHamiltonian ? 1 : 0]);
            Ui.SelectText(Button("ControlUnits"), InputUnits[UnitIndex(s)]);
            Ui.SelectText(Button("WaveTool"), ToolNames[(int)waves.Tool]);
            Button("Resample").Content = s.Input.Count + "…";
            Button("SwitchPanel").Content = curves ? "Show plots" : "Edit waveforms";
            Button("Pin").Background = Palette.Brush(Scene.Active.PinFinal ? palette.Hover : palette.Panel);
            Button("Pin").Foreground = Palette.Brush(Scene.Active.PinFinal ? palette.Accent : palette.Muted);
            Action<string,double> field = (key, x) => {
                var box = Find<TextBox>(key);
                if (!box.IsKeyboardFocusWithin) box.Text = x.ToString("G9", Numbers.Invariant);
            };
            field("Length", s.Duration / Seconds[unit]);
            foreach (string key in new[] { "RF", "YRate", "ZRate", "Detune", "DrawRange" })
            {
                var box = Find<TextBox>(key);
                double rate = key=="RF" ? s.XY : key=="YRate" ? s.Gain(1) : key=="ZRate" ? s.Gain(2) : s.Detuning;
                if (!box.IsKeyboardFocusWithin) box.Text = key=="DrawRange" ? s.Amplitude(s.Limit) :
                    Quantity.Format(rate/Quantity.Turn,"Hz",10);
            }
            field("InitX", s.Initial.X);
            field("InitY", s.Initial.Y);
            field("InitZ", s.Initial.Z);
            Find<StackPanel>("Calibration").Visibility = Shown(s.Normalized || s.Hertz || advanced);
            Find<CheckBox>("LinkZ").IsChecked = s.Linked;
            Find<CheckBox>("LinkY").IsChecked = !s.SeparateY;
            Find<TextBox>("YRate").IsEnabled = s.SeparateY;
            Find<TextBox>("ZRate").IsEnabled = !s.Linked;
            Button("Ensemble").Content = Sweeps[(int)s.Sweep] + (s.Sweep == Sweep.Single ? "" : " · " + run.Members.Length) + "…";
            Find<StackPanel>("EnsembleTools").Visibility = Find<StackPanel>("DisplayMembers").Visibility =
                Button("Response").Visibility = Shown(s.Sweep != Sweep.Single);
            Ui.SelectText(Button("SpinStyle"), MemberStyles[(int)Scene.Active.Members]);
            Ui.SelectText(Button("SpinColor"), Gradients[(int)Scene.Active.Gradient]);
            ShowFinal(run);
            SetAnalysis(Scene);
        }
    }
}

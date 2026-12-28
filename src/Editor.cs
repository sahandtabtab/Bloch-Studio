using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Bloch
{
    sealed partial class Editor
    {
        public readonly Grid Root = Ui.Load("Editor.xaml");
        readonly Window window;
        public Figure Scene { get; private set; }
        readonly SphereView sphere = new SphereView();
        readonly PlotView plot = new PlotView();
        readonly List<Figure> undo = new List<Figure>(), redo = new List<Figure>();
        readonly Stopwatch watch = new Stopwatch();
        readonly PreviewClock clock = new PreviewClock();
        TimeSpan lastRender;
        long lastText;
        Palette palette;
        double playStart;
        internal bool ThrowOnError { get; set; }
        bool dirty, presentation, updating, manualCamera;
        internal bool Playing { get { return watch.IsRunning; } }
        string fileName = "Untitled";

        T Find<T>(string name) where T : class { return (T)Root.FindName(name); }
        Button Button(string name) { return Find<Button>(name); }
        TextBlock Text(string name) { return Find<TextBlock>(name); }
        void Click(string id, Action act)
        {
            Button(id).Click += delegate { Try(act); };
        }

        public Editor(Window window, Figure initial, string libraryHome = null)
        {
            this.window = window;
            Scene = initial;
            Find<Grid>("Viewport").Children.Add(sphere);
            Find<Grid>("Viewport").SizeChanged += delegate { CameraButton(); };
            Find<Grid>("Plot").Children.Add(plot);
            sphere.BeginDrag = delegate { Root.Focus(); };
            sphere.MoveCamera = SetCamera;
            plot.Scrub = Seek;
            if (window != null)
            {
                // Detached WPF popups (including tooltips) look up application
                // resources outside the editor's visual tree.
                var app = Application.Current;
                if (app != null)
                {
                    app.Resources.MergedDictionaries.Add(Root.Resources);
                    window.Closed += delegate { app.Resources.MergedDictionaries.Remove(Root.Resources); };
                }
                window.Content = Root;
                window.PreviewKeyDown += Keys;
                window.Closing += (s, e) => e.Cancel = !MayClose();
                window.Closed += delegate { Stop(); };
                window.AllowDrop = true;
                window.Drop += (s, e) => {
                    var files = e.Data.GetData(DataFormats.FileDrop) as string[];
                    if (draftBeforeReplay != null) return;
                    if (files == null || files.Length != 1) return;
                    Try(() => OpenFile(files[0], false));
                };
            }
            Root.SizeChanged += delegate {
                PulseLayout();
                SizeTimeline();
            };
            Root.PreviewMouseDown += (s, e) => {
                var box = Keyboard.FocusedElement as TextBox;
                if (box != null && !box.IsMouseOver) Root.Focus();
            };
            AttachControls();
            AttachSimulator();
            if (libraryHome != null) PrepareLibrary(libraryHome);
            Refresh();
        }

        void Try(Action action)
        {
            try { action(); }
            catch (Exception e)
            {
                if (window == null || ThrowOnError) throw;
                MessageBox.Show(window, e.Message, "Bloch Studio", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        bool MayClose()
        {
            if (draftBeforeReplay != null) Replay();
            if (!dirty) return true;
            var answer = MessageBox.Show(window, "Save your changes to this figure?", "Bloch Studio",
                MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            if (answer == MessageBoxResult.No) return true;
            if (answer == MessageBoxResult.Yes) Try(Save);
            return !dirty;
        }

        public void Edit(Action<Figure> change)
        {
            if (draftBeforeReplay != null) return;
            var next = Scene.Copy();
            change(next);
            if (!next.Layers.Any(l => l.Run != null && l.Run.Rwa != null))
                next.Plots.Remove(Channel.RwaAngle);
            if (next.Time < next.Start || next.Time > next.End) next.Seek(next.Time);
            // A view edit (including a menu or visibility toggle) can make a
            // previously hidden high-frequency curve too dense to render.
            try { next.SyncDrives(); next.Validate(); }
            catch (InvalidDataException ex)
            {
                if (window == null || ThrowOnError) throw;
                Refresh();
                if (next.Frame.Lab) Find<DockPanel>("FrequencyRow").Visibility = Visibility.Visible;
                MessageBox.Show(window, ex.Message, "Bloch Studio", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (undo.Count == 32) undo.RemoveAt(0);
            undo.Add(Scene);
            // Large ensembles share immutable runs across style edits.
            while (undo.Count > 1 && undo.SelectMany(f => f.Layers).Where(l => l.Run != null)
                .SelectMany(l => new[] { l.Run, l.Pin }).Where(r => r != null).Distinct()
                .Sum(r => (long)r.Members.Length * (r.Mean.Count + (r.Rwa == null ? 0 : r.Rwa.Mean.Count))) > 5000000)
                undo.RemoveAt(0);
            redo.Clear();
            ChangeFigure(next);
            dirty = true;
            Refresh();
        }

        void ChangeFigure(Figure next)
        {
            bool retime = next.Time != Scene.Time || next.Start != Scene.Start || next.End != Scene.End ||
                next.PlaybackSeconds != Scene.PlaybackSeconds || next.Loop != Scene.Loop;
            if (next.Duration <= 0) Stop();
            if (next.Keys.Count != Scene.Keys.Count || !next.Keys.SequenceEqual(Scene.Keys)) manualCamera = false;
            Scene = next;
            Scene.WavePlacement = presentation && WavePicture.Source(Scene) != null ? 2 : 0;
            if (draftBeforeReplay == null && Scene.Active.Run != null && designing) QueueRecovery();
            if (Playing && retime) Anchor();
        }

        void Restore(List<Figure> source, List<Figure> destination)
        {
            if (source.Count == 0 || draftBeforeReplay != null) return;
            destination.Add(Scene);
            var previous = source.Last();
            if (Playing && Editing && previous.Active.Run!=null && previous.Duration>0)
                previous.Seek(previous.Start + previous.Duration * ((Scene.Time-Scene.Start)/Scene.Duration));
            else if (Playing) previous.Seek(Scene.Time);
            ChangeFigure(previous);
            source.RemoveAt(source.Count - 1);
            dirty = true;
            Refresh();
        }

        void SetCamera(Camera camera)
        {
            manualCamera = Playing && Scene.Keys.Count > 0;
            Scene.View = camera;
            if (!Scene.Demo && draftBeforeReplay == null) dirty = true;
            Button("Zoom").Content = ZoomLabel(camera);
            sphere.DrawFrame();
        }

        void AddKey()
        {
            manualCamera = false;
            if (Scene.Duration > 0) Edit(f => f.Keys[f.Time] = f.View);
        }

        void CameraButton()
        {
            bool narrow = Find<Grid>("Viewport").ActualWidth < 655;
            string label = Scene.Keys.Count == 0 ? "Camera" : "Keys · " + Scene.Keys.Count;
            Ui.ButtonText(Button("Camera"), "Camera", narrow ? null : label);
        }

        void SizeTimeline()
        {
            double height = Math.Max(580, Root.ActualHeight);
            int rows = Scene.Plots.Count;
            double target = rows == 0 ? 86 : rows == 1 ? (height < 760 ? 153 : 180) :
                Math.Min(90 + rows * (height < 760 ? 62 : 82), Math.Max(90 + rows * 35, height * .44));
            if (rows > 8) target = Math.Min(target, height - 220);
            Find<Border>("Timeline").Height = ShowWaves ? Math.Min(340, Math.Max(226, height * .375)) : target;
        }

        void CameraOptions()
        {
            double at = Scene.Time;
            Camera view = Scene.View;
            var options = new System.Collections.Generic.Dictionary<string, Action>();
            options.Add(Scene.Keys.ContainsKey(at) ? "Update keyframe     K" : "Add keyframe     K",
                () => { manualCamera = false; Edit(f => f.Keys[at] = view); });
            if (Scene.Keys.ContainsKey(at))
                options.Add("Remove keyframe", () => Edit(f => { f.Keys.Remove(at); f.Seek(f.Time); }));
            if (Scene.Keys.Count > 0)
            {
                options.Add(Scene.Ease ? "Switch to linear motion" : "Switch to smooth motion",
                    () => Edit(f => { f.Ease = !f.Ease; f.Seek(f.Time); }));
                options.Add("Clear camera track", () => Edit(f => { f.Keys.Clear(); f.Ease = true; }));
            }
            options.Add(Scene.Keys.Count == 0 ? "360° orbit" : "Replace track with 360° orbit", () => Edit(f => f.Orbit()));
            Ui.Options(Button("Camera"), options.Keys.ToArray(), -1, i => Try(options.Values.ElementAt(i)));
        }

        static string ZoomLabel(Camera camera)
        {
            return (camera.Zoom * 100).ToString(camera.Zoom < .01 ? "G2" : "0", Numbers.Invariant) + "%";
        }

        void Zoom(double factor)
        {
            Camera c = Scene.View;
            if (factor == 0)
            {
                double peak = Scene.Layers.Where(l => l.Visible).Select(l => l.Data.Peak * l.Scale).DefaultIfEmpty(1).Max();
                c.Zoom = Numbers.Clamp(1 / Math.Max(1, peak), 1e-18, 1);
            }
            else c.Zoom = Numbers.Clamp(c.Zoom * factor, 1e-18, 8);
            SetCamera(c);
        }

        public void Seek(double time)
        {
            manualCamera = false;
            Scene.Seek(time);
            if (Playing) Anchor();
            Frame();
        }

        void Step(int direction)
        {
            var l = Scene.Active;
            int i = l.Data.Index(l.Local(Scene.Time));
            double at = l.Data.Time(i) + l.Offset;
            if (direction < 0 && at >= Scene.Time) i--;
            if (direction > 0 && at <= Scene.Time) i++;
            Seek(i < 0 ? Scene.Start : i >= l.Data.Count ? Scene.End : l.Data.Time(i) + l.Offset);
        }

        void Anchor()
        {
            playStart = Scene.Time;
            lastRender = TimeSpan.MinValue;
            clock.Reset();
            lastText = -100;
            watch.Restart();
            lastPass = 0;
        }

        void Play()
        {
            if (Playing || Scene.Duration <= 0) { Stop(); return; }
            if (Scene.Time >= Scene.End) Scene.Seek(Scene.Start);
            manualCamera = false;
            Anchor();
            CompositionTarget.Rendering += Playback;
            Ui.ButtonText(Button("Play"), "Pause");
            Button("FocusPlay").Content = "Pause";
        }

        void Playback(object sender, EventArgs args)
        {
            var stamp = ((RenderingEventArgs)args).RenderingTime;
            if (stamp == lastRender || !Playing) return;
            if (plot.IsMouseCaptured || waves.Scrubbing) { Anchor(); return; }
            lastRender = stamp;
            double seconds = Scene.PlaybackSeconds;
            double span = Scene.Duration, start = Scene.Start;
            double elapsed = watch.Elapsed.TotalSeconds;
            double remaining = seconds * ((Scene.End - playStart) / span);
            if (elapsed >= remaining && Editing && draftBeforeReplay == null)
            {
                double pass = 1 + Math.Floor((elapsed-remaining)/seconds);
                if (pass != lastPass)
                {
                    lastPass = pass;
                    completed = Scene.Copy();
                    Button("Replay").IsEnabled = !computing;
                }
            }
            if (!Scene.Loop && elapsed >= remaining)
            {
                Stop();
                Seek(Scene.End);
                return;
            }
            double shown = clock.Advance(elapsed);
            double time = Scene.Loop && shown >= remaining ?
                start + ((shown - remaining) % seconds) / seconds * span :
                Math.Min(Scene.End, playStart + shown / seconds * span);
            if (manualCamera) Scene.Time = time;
            else Scene.Seek(time);
            Frame();
        }

        void Stop()
        {
            if (!watch.IsRunning) return;
            CompositionTarget.Rendering -= Playback;
            watch.Stop();
            UpdateReadouts();
            Button("FocusPlay").Content = "Play";
            Ui.ButtonText(Button("Play"), "Play");
        }

        void Present()
        {
            presentation = !presentation;
            foreach (string id in new[] { "Left", "Right", "TopBar", "Timeline", "Legend", "ViewBar" })
                Find<FrameworkElement>(id).Visibility = presentation ? Visibility.Collapsed : Visibility.Visible;
            sphere.ToolTip = presentation ? null : "Drag to orbit · Scroll to zoom · Double-click to reset";
            Find<StackPanel>("FocusActions").Visibility = Shown(presentation);
            Button("FocusPlay").Content = Playing ? "Pause" : "Play";
            Scene.WavePlacement = presentation && WavePicture.Source(Scene) != null ? 2 : 0;
            Frame();
            Root.Focus();
        }

        void Keys(object sender, KeyEventArgs args)
        {
            if (waves.Drawing)
            {
                if (args.Key == Key.Escape) waves.Abort();
                args.Handled = true;
                return;
            }
            if (computing && args.Key != Key.Space) { args.Handled = true; return; }
            if (Keyboard.FocusedElement is TextBox) return;
            if (draftBeforeReplay != null && args.Key == Key.Escape && !presentation)
            { Replay(); args.Handled = true; return; }
            if (picking && args.Key == Key.Escape)
            { picking = false; RefreshPulseTools(); args.Handled = true; return; }
            if (draftBeforeReplay != null && Keyboard.Modifiers == ModifierKeys.Control) { args.Handled = true; return; }
            if (ShowWaves && !presentation && waves.IsKeyboardFocusWithin && WaveKey(args.Key))
            { args.Handled = true; return; }
            if (Keyboard.Modifiers == ModifierKeys.Control)
            {
                switch (args.Key)
                {
                    case Key.I: Try(() => Import(false)); break;
                    case Key.O: Try(Open); break;
                    case Key.S: Try(Save); break;
                    case Key.E: Try(ExportFigure); break;
                    case Key.Z: Restore(undo, redo); break;
                    case Key.Y: Restore(redo, undo); break;
                    default: return;
                }
            }
            else if (Keyboard.Modifiers == ModifierKeys.None)
            {
                switch (args.Key)
                {
                    case Key.Left: Step(-1); break;
                    case Key.Right: Step(1); break;
                    case Key.Home: Seek(Scene.Start); break;
                    case Key.End: Seek(Scene.End); break;
                    case Key.Space: if (!args.IsRepeat) Play(); break;
                    case Key.K: if (!args.IsRepeat) AddKey(); break;
                    case Key.F: if (!args.IsRepeat) Present(); break;
                    case Key.Escape: if (presentation) Present(); break;
                    default: return;
                }
            }
            else return;
            args.Handled = true;
        }
    }
}

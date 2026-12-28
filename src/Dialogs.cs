using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace Bloch
{
    // Only the built-in editor markup is loaded. User files supply plain text and numbers.
    sealed class Form
    {
        readonly Window dialog;
        readonly StackPanel content;
        readonly TextBlock error;
        readonly Button confirm;

        public Form(Window owner, Grid root, string title, string action, double width = 420, bool readOnly = false)
        {
            dialog = new Window { Owner = owner, Title = title, WindowStartupLocation = WindowStartupLocation.CenterOwner,
                SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize, Width = width, ShowInTaskbar = false,
                MaxHeight = SystemParameters.WorkArea.Height, FontFamily = TextElementFont(root), FontSize = 16,
                Background = (Brush)root.FindResource("Panel"), Foreground = (Brush)root.FindResource("Ink") };
            var box = new StackPanel { Margin = new Thickness(24, 21, 24, 20) };
            dialog.Content = new ScrollViewer { Content = box, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Background = dialog.Background };
            box.Children.Add(new TextBlock { Text = title, Style = (Style)root.FindResource("Heading") });
            content = new StackPanel();
            box.Children.Add(content);
            error = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = (Brush)root.FindResource("Gold") };
            box.Children.Add(error);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 14, 0, 0) };
            if (!readOnly) buttons.Children.Add(new Button { Content = "Cancel", IsCancel = true, Margin = new Thickness(0, 0, 10, 0) });
            confirm = new Button { Content = action, Style = (Style)root.FindResource("Primary"), IsDefault = true };
            if (readOnly) confirm.IsCancel=true;
            buttons.Children.Add(confirm);
            box.Children.Add(buttons);
        }

        static FontFamily TextElementFont(Grid root)
        {
            return (FontFamily)root.GetValue(System.Windows.Documents.TextElement.FontFamilyProperty);
        }

        public void Add(UIElement element) { content.Children.Add(element); }

        public void Note(string text)
        {
            content.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 15,
                Foreground = (Brush)dialog.FindResource("Muted"), Margin = new Thickness(0, 0, 0, 10) });
        }

        public CheckBox Check(string name, bool value)
        {
            var check = new CheckBox { Content = name, IsChecked = value, Margin = new Thickness(0, 2, 0, 6) };
            content.Children.Add(check);
            return check;
        }

        public T Row<T>(string caption, T widget) where T : Control
        {
            var row = new DockPanel { Margin = new Thickness(0, 3, 0, 7) };
            row.Children.Add(new TextBlock { Width = 124, Text = caption, VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(widget);
            content.Children.Add(row);
            return widget;
        }

        public Button Choice(string caption, string[] options, int index, Action<int> changed)
        {
            var button = Row(caption, new Button { Style = (Style)dialog.FindResource("Field") });
            Ui.SelectText(button, options[index]);
            button.Click += delegate {
                Ui.Options(button, options, index, i => {
                    index = i;
                    Ui.SelectText(button, options[i]);
                    changed(i);
                });
            };
            return button;
        }

        public bool Accept(Action validate)
        {
            confirm.Click += delegate {
                try { validate(); dialog.DialogResult = true; }
                catch (Exception ex) { error.Text = ex.Message; }
            };
            return dialog.ShowDialog() == true;
        }
    }

    sealed partial class Editor
    {
        void About()
        {
            var assembly = typeof(App).Assembly;
            var form = new Form(window, Root, "About Bloch Studio", "Close", 580, true);
            form.Note("Version " + assembly.GetName().Version.ToString(3));
            using (var reader = new StreamReader(assembly.GetManifestResourceStream("LICENSE")))
            {
                string text = reader.ReadToEnd().Replace("\r\n", "\n").Trim();
                foreach (var paragraph in text.Split(new[] { "\n\n" }, StringSplitOptions.None))
                    form.Note(paragraph.Replace('\n', ' '));
            }
            form.Accept(() => { });
        }

        void Open()
        {
            var file = new OpenFileDialog { Filter = "Bloch Studio project|*.bloch|CSV trajectory|*.csv", Title = "Open a project or import data" };
            if (file.ShowDialog(window) == true) OpenFile(file.FileName, false);
        }

        void Import(bool reload)
        {
            var file = new OpenFileDialog { Filter = "CSV trajectory|*.csv|Text file|*.txt", Title = reload ? "Reload trajectory" : "Import CSV" };
            if (file.ShowDialog(window) == true) OpenFile(file.FileName, reload);
        }

        internal void OpenFile(string path, bool reload)
        {
            if (!reload && string.Equals(Path.GetExtension(path), ".bloch", StringComparison.OrdinalIgnoreCase))
            {
                Figure next;
                using (var stream = File.OpenRead(path)) next = Project.Load(stream);
                if (!MayClose()) return;
                completed = null;
                ChangeFigure(next);
                fileName = Path.GetFileName(path);
                dirty = false;
                undo.Clear();
                redo.Clear();
                Refresh();
                return;
            }
            if (!reload && !Scene.Demo && Scene.Layers.Count >= Figure.MaxLayers)
                throw new InvalidDataException("Remove a trajectory before adding another one.");
            CsvTable csv;
            using (var file = File.OpenText(path)) csv = new CsvTable(file);
            var form = new Form(window, Root, reload ? "Reload trajectory" : "Import trajectory", reload ? "Replace samples" : "Import");
            form.Note(Path.GetFileName(path) + "  ·  " + csv.Count + " rows, " + csv.First.Length + " columns");
            var header = form.Check("First row contains column names", csv.Header);
            int[] cols = (int[])csv.Columns.Clone();
            string[] options = csv.First.Select((s, i) => (i + 1) + "   " + (s.Length > 19 ? s.Substring(0, 18) + "…" : s)).ToArray();
            for (int i = 1; i <= 3; ++i)
            {
                int c = i;
                form.Choice("XYZ"[i - 1] + " component", options, cols[i], j => cols[c] = j);
            }
            TextBox duration = new TextBox { Text = reload && Scene.Active.Data.Count > 1 ?
                Numbers.Exact(Scene.Active.End - Scene.Active.Start) : "5", IsEnabled = cols[0] == -1 };
            form.Choice("Time (s)", new[] { "Use duration" }.Concat(options).ToArray(), cols[0] + 1, i => {
                cols[0] = i - 1;
                duration.IsEnabled = i == 0;
            });
            form.Row("Duration (s)", duration);
            form.Note("Without timestamps, duration spaces samples evenly. A single row gives a still figure.");
            Sampling mode = reload ? Scene.Active.Sampling : Sampling.Linear;
            form.Choice("Between rows", Modes, (int)mode, i => mode = (Sampling)i);
            form.Note("Linear XYZ interpolates the vector. Choose Hold samples to display only recorded values.");
            Track data = null;
            if (form.Accept(() => data = csv.Map(header.IsChecked == true, cols,
                cols[0] == -1 ? Numbers.Read(duration.Text, "Duration") : 0)))
                ImportTrack(data, Path.GetFileNameWithoutExtension(path), mode, reload);
        }

        public void ImportTrack(Track data, string name, Sampling mode, bool reload)
        {
            Edit(f => {
                if (reload)
                {
                    if (f.Active.Run != null) throw new InvalidDataException("Use Import controls to change a simulation.");
                    f.Active.Data = data;
                    f.Active.Sampling = mode;
                }
                else
                {
                    if (f.Demo) { f.Layers.Clear(); f.Keys.Clear(); f.Ease = true; f.RunSeconds = null; }
                    int index = f.Layers.Count;
                    var layer = new Layer { Data = data, Name = name.Substring(0, Math.Min(name.Length, 100)),
                        Color = index % 6, Sampling = mode };
                    f.Layers.Add(layer);
                    f.Selected = index;
                    if (index == 0)
                    {
                        f.Time = Playing ? layer.Start : layer.End;
                        f.View = Camera.Home;
                    }
                }
                f.Demo = false;
            });
        }

        void Save()
        {
            var snapshot = Scene.Copy();
            var dialog = new SaveFileDialog { Filter = "Portable Bloch Studio project|*.bloch", DefaultExt = ".bloch",
                OverwritePrompt = true, FileName = fileName == "Untitled" ? "Figure.bloch" : fileName };
            if (dialog.ShowDialog(window) != true) return;
            Project.WriteFile(dialog.FileName, stream => Project.Save(snapshot, stream));
            fileName = Path.GetFileName(dialog.FileName);
            Scene.Demo = false;
            dirty = false;
            Refresh();
        }

        internal void ExportFigure()
        {
            var snapshot = Scene.Copy();
            var form = new Form(window, Root, "Export figure", "Choose file…");
            form.Note("Stills use the current view. Animations follow the camera keys over the full data range.");
            var formats = new[] { "SVG · editable text", "PDF · vector outlines", "PNG · raster image",
                "GIF · animation", "ZIP · PNG sequence", "MP4 · H.264 video" };
            var movies = new[] { MovieFormat.Gif, MovieFormat.PngSequence, MovieFormat.Mp4 };
            int format = 0;
            var mm = new TextBox { Text = "88" };
            var pixels = new TextBox();
            var fps = new TextBox { IsEnabled = snapshot.Duration > 0 };
            var seconds = new TextBox { Text = Numbers.Exact(snapshot.PlaybackSeconds), IsEnabled = snapshot.Duration > 0 };
            bool lab = snapshot.Frame.Lab;
            double originalHz = snapshot.Frame.Hz;
            var frequency = new TextBox { Text = Numbers.Exact(snapshot.Frame.Hz),
                ToolTip = "Larmor frequency in Hz for this export only" };
            var interpolate = new CheckBox { Content = "Interpolate XYZ between samples", IsChecked = true,
                Visibility = Visibility.Collapsed, Margin = new Thickness(0, 2, 0, 6),
                ToolTip = "Smooth moving vectors and paths. Clear to use each layer’s sampling setting." };
            Func<FramePlan> timing = () => new FramePlan(movies[format - 3],
                Numbers.Read(seconds.Text, "Duration"), Numbers.Read(fps.Text, "Frames per second"));
            var info = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 14 };
            var dimensions = new TextBlock { FontSize = 15, Margin = new Thickness(0, 4, 0, 4) };
            CheckBox include = null;
            CheckBox transparent = null;
            CheckBox controls = null;
            var chosen = snapshot.Plots.ToArray();
            Action updatePlots = () => {
                snapshot.Plots.Clear();
                if (include != null && include.IsChecked == true) snapshot.Plots.AddRange(chosen);
                if (controls != null && controls.IsChecked == true)
                    foreach (var c in Channels.Fields) if (!snapshot.Plots.Contains(c)) snapshot.Plots.Add(c);
            };
            Action describe = () => {
                if (include == null) return;
                updatePlots();
                double w;
                bool raster = format >= 2;
                int rows = snapshot.Plots.Count;
                dimensions.Text = "";
                if (double.TryParse(raster ? pixels.Text : mm.Text, System.Globalization.NumberStyles.Float,
                    Numbers.Invariant, out w) && w > 0 && w <= 6000)
                {
                    double h = w * ExportPage.PageHeight(rows,snapshot.WavePlacement) / Projection.Size;
                    if (format == 5) h = FramePlan.VideoHeight(h);
                    dimensions.Text = Numbers.Short(w) + " × " + Numbers.Short(raster ? Math.Round(h) : h) + (raster ? " px" : " mm");
                }
                if (format < 3) { info.Text = ""; return; }
                if (snapshot.Duration <= 0) { info.Text = "A still figure has no animation to export."; return; }
                try
                {
                    var plan = timing();
                    info.Text = plan.Count + (plan.Count == 1 ? " frame" : " frames") + "  ·  " +
                        Numbers.Short(plan.Seconds) + " s  ·  " + Numbers.Short(plan.Rate) + " fps";
                    if (format == 3) info.Text += snapshot.Loop ? "  ·  Loop" : "  ·  Play once";
                    double hz = lab ? Quantity.Read(frequency.Text, "Hz") : originalHz;
                    if (lab && snapshot.Duration * Math.Abs(hz) * 8 > plan.Count)
                        info.Text += "\nFewer than 8 frames per Larmor turn. Increase duration or fps to avoid apparent slow or reversed motion.";
                    else if (snapshot.Layers.Any(l => l.Visible && l.Run!=null &&
                        snapshot.Duration*l.Run.Sequence.Modulation(hz,lab)*8 > plan.Count))
                        info.Text += "\nFast drive modulation. Increase duration or fps to resolve the oscillations.";
                }
                catch (InvalidDataException ex) { info.Text = ex.Message; }
            };
            Action<int> selectFormat = i => {
                format = i;
                ((DockPanel)mm.Parent).Visibility = i < 2 ? Visibility.Visible : Visibility.Collapsed;
                ((DockPanel)pixels.Parent).Visibility = i >= 2 ? Visibility.Visible : Visibility.Collapsed;
                ((DockPanel)seconds.Parent).Visibility = ((DockPanel)fps.Parent).Visibility =
                    i >= 3 ? Visibility.Visible : Visibility.Collapsed;
                pixels.Text = i == 3 ? "640" : i >= 4 ? "1080" : "2048";
                interpolate.Visibility = i >= 3 ? Visibility.Visible : Visibility.Collapsed;
                fps.Text = i >= 4 ? "30" : "25";
                transparent.IsEnabled = i != 3 && i != 5;
                if (!transparent.IsEnabled) transparent.IsChecked = false;
                transparent.Visibility = transparent.IsEnabled ? Visibility.Visible : Visibility.Collapsed;
                describe();
            };
            form.Choice("Format", formats, 0, selectFormat);
            form.Row("Width (mm)", mm);
            form.Row("Width (px)", pixels);
            form.Row("Duration (s)", seconds);
            form.Row("Target fps", fps);
            form.Choice("Figure theme", Themes, snapshot.Theme, i => snapshot.Theme = i);
            form.Choice("View", Frames, lab ? 1 : 0, i => {
                lab = i == 1;
                ((DockPanel)frequency.Parent).Visibility = Shown(lab);
                describe();
            });
            form.Row(ReferenceFrame.FrequencyLabel, frequency);
            ((DockPanel)frequency.Parent).Visibility = Shown(lab);
            frequency.TextChanged += delegate { describe(); };
            mm.TextChanged += delegate { describe(); };
            pixels.TextChanged += delegate { describe(); };
            fps.TextChanged += delegate { describe(); };
            seconds.TextChanged += delegate { describe(); };
            include = form.Check(snapshot.Plots.Count == 0 ? "Include plots (enable in Plots first)" :
                "Include visible plots (" + snapshot.Plots.Count + ")", false);
            include.IsEnabled = snapshot.Plots.Count > 0;
            include.Click += delegate { describe(); };
            if (snapshot.Layers.Any(l => l.Visible && l.Run != null))
            {
                controls = form.Check("Include all three controls (rad/s)", false);
                controls.Click += delegate { describe(); };
                form.Choice("Waveforms", new[] { "Off", "Below figure", "Corner inset" }, snapshot.WavePlacement,
                    i => { snapshot.WavePlacement = i; describe(); });
                form.Note("Waveforms show the programmed envelopes, including any pin. Control plots show the applied field.");
                if (snapshot.Layers.Any(l => l.Run != null && l.Run.Sequence.FrequencyDependent))
                    form.Note("A Larmor frequency override recalculates affected drives for this export.");
            }
            transparent = form.Check("Transparent background", false);
            form.Add(interpolate);
            form.Add(dimensions);
            form.Add(info);
            selectFormat(0);
            double size = 0;
            Animation animation = null;
            if (!form.Accept(() => {
                updatePlots();
                snapshot.Frame = new ReferenceFrame(lab, lab ? Quantity.Read(frequency.Text, "Hz") : originalHz);
                snapshot.SyncDrives();
                if (snapshot.WavePlacement != 0 && WavePicture.Source(snapshot).Run.Sequence.Hidden == 7)
                    throw new InvalidDataException("Show at least one waveform or set Waveforms to Off.");
                snapshot.Validate();
                if (snapshot.Plots.Any(c => c.IsField()) && !snapshot.Layers.Any(l => l.Visible && l.Run != null))
                    throw new InvalidDataException("Show a simulated trajectory to export its controls.");
                if (snapshot.Plots.Contains(Channel.RwaAngle) && !snapshot.Layers.Any(l => l.Visible && l.Run != null && l.Run.Rwa != null))
                    throw new InvalidDataException("Show a linear drive to export the RWA deviation.");
                if (snapshot.Plots.Any(c => c.IsComparison())
                    && snapshot.Layers.Count(l => l.Visible) < 2)
                    throw new InvalidDataException("Show two trajectories to export comparison plots.");
                if (format >= 2)
                {
                    size = Numbers.Range(Numbers.Read(pixels.Text, "Pixel width"), 64, 6000, "Pixel width");
                    if (size != (int)size) throw new InvalidDataException("Use a whole pixel count.");
                    if (format >= 3)
                        animation = new Animation(snapshot, (int)size, timing(), transparent.IsChecked == true,
                            snapshot.Plots.Count > 0, interpolate.IsChecked == true);
                }
                else size = Numbers.Range(Numbers.Read(mm.Text, "Width"), 5, 2000, "Width");
            })) return;
            var ext = new[] { "svg", "pdf", "png", "gif", "zip", "mp4" }[format];
            var save = new SaveFileDialog { Filter = ext.ToUpperInvariant() + " figure|*." + ext, DefaultExt = "." + ext,
                FileName = "Figure." + ext, OverwritePrompt = true };
            if (save.ShowDialog(window) != true) return;
            if (animation != null) { RenderAnimation(animation, save.FileName); return; }
            var art = new ExportPage(snapshot, transparent.IsChecked == true, snapshot.Plots.Count > 0);
            Project.WriteFile(save.FileName, output => {
                if (format == 0) Export.Svg(art, output, size);
                else if (format == 1) Export.Pdf(art, output, size);
                else Export.Png(art, output, (int)size);
            });
        }

        internal void RenderAnimation(Animation animation, string path)
        {
            var dialog = new Window {
                Owner = window, Title = "Export animation", WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Width = 375, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
                Background = Palette.Brush(palette.Panel), Foreground = Palette.Brush(palette.Ink), ShowInTaskbar = false
            };
            var panel = new StackPanel { Margin = new Thickness(22) };
            dialog.Content = panel;
            var label = new TextBlock { FontSize = 16, Text = "Preparing frames…" };
            var bar = new ProgressBar { Maximum = animation.Count, Height = 8, Margin = new Thickness(0, 12, 0, 18),
                Foreground = Palette.Brush(palette.Accent) };
            var cancel = new Button { Content = "Cancel", Padding = new Thickness(14, 6, 14, 6), HorizontalAlignment = HorizontalAlignment.Right };
            panel.Children.Add(label);
            panel.Children.Add(bar);
            panel.Children.Add(cancel);
            var cancellation = new CancellationTokenSource();
            bool done = false;
            Exception failure = null;
            cancel.Click += delegate { dialog.Close(); };
            dialog.Closing += (s, e) => {
                if (done) return;
                e.Cancel = true;
                cancellation.Cancel();
                cancel.IsEnabled = false;
                label.Text = "Cancelling…";
            };
            var worker = new Thread(() => {
                try
                {
                    animation.WriteFile(path, frame => {
                        cancellation.Token.ThrowIfCancellationRequested();
                        dialog.Dispatcher.BeginInvoke(new Action(() => {
                            bar.Value = frame;
                            label.Text = "Frame " + frame + " of " + animation.Count;
                        }));
                    });
                }
                catch (OperationCanceledException) { }
                catch (Exception ex) { failure = ex; }
                finally
                {
                    dialog.Dispatcher.BeginInvoke(new Action(() => { done = true; dialog.Close(); }));
                }
            });
            worker.SetApartmentState(ApartmentState.STA);
            dialog.Loaded += delegate { worker.Start(); };
            dialog.ShowDialog();
            cancellation.Dispose();
            if (failure != null) throw new IOException("Animation export failed. " + failure.Message, failure);
        }
    }
}

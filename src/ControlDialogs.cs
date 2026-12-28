using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using V = System.Windows.Media.Media3D.Vector3D;

namespace Bloch
{
    sealed partial class Editor
    {
        void ResizeControls()
        {
            var form = new Form(window, Root, "Resample controls", "Resample");
            form.Note(Current.Mode == Sampling.Hold ?
                "Hold field preserves each channel’s integrated area. Rotations about different axes can still change the final state." :
                "Linear field samples the ramps on a uniform time grid. A coarse grid can miss narrow features.");
            var count = form.Row("Samples", new TextBox { Text = Current.Input.Count.ToString() });
            Track result = null;
            if (form.Accept(() => result = WaveStroke.Resize(Current, Current.Duration, int.Parse(count.Text), true)))
                Modify(s => s.Input = result);
        }

        void LoadControls()
        {
            var open = new OpenFileDialog { Title = "Import controls", Filter = "Control sequence|*.csv;*.txt" };
            if (open.ShowDialog(window) != true) return;
            CsvTable table;
            using (var reader = File.OpenText(open.FileName)) table = new CsvTable(reader, true);
            var form = new Form(window, Root, "Import controls", "Apply");
            form.Note("Replace the three waveforms on this layer. The first and last times bound the sequence. With Hold field, each value applies until the next row.");
            if (table.IdealPi) form.Note("The CSV also specifies an ideal (π)ₓ rotation at the midpoint.");
            var header = form.Check("First row has column names", table.Header);
            var cols = (int[])table.Columns.Clone();
            var names = table.First.Select((s, i) => i + 1 + "    " + s).ToArray();
            int timeUnit = table.Header ? 0 : unit;
            bool normalized = table.Header ? table.First[cols[1]].ToLowerInvariant().StartsWith("u") : Current.Normalized;
            bool hertz = !table.Header && Current.Hertz;
            var sampling = Current.Mode;
            for (int i = 1; i <= 3; i++)
            {
                int c = i;
                form.Choice("XYZ"[i-1] + " control", names, cols[c], n => cols[c] = n);
            }
            form.Choice("Time", new[] { "Use current length" }.Concat(names).ToArray(), cols[0] + 1, n => cols[0] = n - 1);
            form.Choice("Time units", Units, timeUnit, n => timeUnit = n);
            form.Choice("Values", InputUnits, normalized ? 0 : hertz ? 2 : 1, n => { normalized = n == 0; hertz = n == 2; });
            form.Choice("Between rows", Between, (int)sampling, n => sampling = (Sampling)n);
            var s2 = Current.Copy();
            if (!form.Accept(() => {
                var data = table.Map(header.IsChecked == true, cols, Current.Duration);
                double factor = cols[0] < 0 ? 1 : Seconds[timeUnit];
                var rows = Enumerable.Range(0, data.Count);
                s2.IdealPi = table.IdealPi;
                s2.Input = new Track(rows.Select(i => data.Time(i) * factor), rows.Select(i => data.At(i) * (hertz ? Quantity.Turn : 1)));
                s2.Hertz = hertz;
                s2.Normalized = normalized;
                s2.Mode = sampling;
                s2.FitRange();
                s2.Validate();
            })) return;
            unit = timeUnit;
            curves = true;
            Submit(s2, false, s2.Input.End);
        }

        static void WriteText(string path, string text)
        {
            Project.WriteFile(path, stream => {
                var bytes = new UTF8Encoding(false).GetBytes(text);
                stream.Write(bytes, 0, bytes.Length);
            });
        }

        void SaveControls()
        {
            string frame = Scene.Frame.Lab ? " · lab" : " · rotating";
            Ui.Options(Button("SaveWaves"), new[] { "Control values", "Physical field (rad/s)" + frame,
                "Magnetization XYZ" + frame, "Final states" + frame }, -1,
                i => Try(() => ExportData(i)));
        }

        void ExportData(int choice)
        {
            var dialog = new SaveFileDialog { Title = "Save CSV", DefaultExt = ".csv", Filter = "CSV|*.csv", OverwritePrompt = true,
                FileName = new[] { "Controls", "Field", "Magnetization", "Final states" }[choice] + ".csv" };
            if (dialog.ShowDialog(window) == true) WriteText(dialog.FileName, DataCsv(Scene.Active.Run, choice, Scene.Frame));
        }

        internal static string DataCsv(SpinRun run, int choice, ReferenceFrame frame = default(ReferenceFrame))
        {
            var s = run.Sequence;
            // A zero-duration event cannot be encoded as a finite row.
            string marker = s.IdealPi ? CsvTable.IdealMarker + "\n" : "";
            if (choice == 0) return marker + (s.Normalized ? "t,ux,uy,uz\n" : "t,bx,by,bz\n") + Project.Rows(s.Input);
            if (choice == 1) return marker + "t,bx,by,bz\n" + Project.Rows(frame.Fields(s));
            if (choice == 2) return "t,Mx,My,Mz\n" + Project.Rows(frame.Path(run.Mean, run.Value, true));
            var csv = new StringBuilder("gain,offset,weight,Mx,My,Mz\n");
            for (int j = 0; j < run.Members.Length; ++j)
            {
                V p = run.Members[j], v = frame.At(run.Final(j), run.Mean.End);
                csv.AppendLine(string.Join(",", new[] { p.X,p.Y,p.Z,v.X,v.Y,v.Z }.Select(Numbers.Exact)));
            }
            return csv.ToString();
        }

        internal static V[] ReadMembers(TextReader reader)
        {
            var table = new CsvTable(reader);
            if (table.First.Length != 3)
                throw new InvalidDataException("Expected gain, offset (rad/s), weight.");
            var track = table.Map(table.First[0].ToLowerInvariant() == "gain", new[] { -1, 0, 1, 2 }, 1);
            return Enumerable.Range(0, track.Count).Select(track.At).ToArray();
        }

        static double ReadSweep(string input, bool rate)
        {
            return rate ? Quantity.Angular(input,"") : Numbers.Read(input,"Gain");
        }

        void ChooseEnsemble(bool start = false)
        {
            var s = Current.Copy();
            if (start) s.Sweep = Sweep.Rabi;
            s.Probe = -1;
            var form = new Form(window, Root, "Spin ensemble", "Apply", 468);
            form.Note("Each spin starts at the same magnetization. Offsets add to the Z field. Enter rad/s or use a frequency such as 250 Hz.");
            Action update = null;
            var count = new TextBox { Text = s.Count.ToString() };
            form.Choice("Vary", Sweeps, (int)s.Sweep, i => {
                s.Sweep = (Sweep)i;
                int n;
                if (s.Sweep == Sweep.Grid && int.TryParse(count.Text, out n) && n > 32) count.Text = "15";
                update();
            });
            form.Row("Per axis", count);
            var weight = form.Choice("Weights", new[] { "Uniform", "Gaussian (±3σ)" }, s.Gaussian ? 1 : 0, i => { s.Gaussian = i == 1; update(); });
            Func<string, double, TextBox> number = (label, x) => form.Row(label, new TextBox { Text = Numbers.Exact(x) });
            var g0 = number("Min gain", s.MinGain);
            var g1 = number("Max gain", s.MaxGain);
            var z0 = number("Min offset", s.MinOffset);
            var z1 = number("Max offset", s.MaxOffset);
            var global = form.Check("Scale all three drives with RF gain",s.GlobalGain);
            bool centered = false;
            var entry = form.Choice("Enter as",new[] { "Minimum / maximum", "Center / spread" },0,i=>{
                bool center = i==1;
                if (center == centered) return;
                double scale = s.Gaussian ? 3 : 1;
                foreach (var pair in new[] { new[] {g0,g1}, new[] {z0,z1} })
                {
                    try
                    {
                        double a = ReadSweep(pair[0].Text,pair[0]==z0);
                        double b = ReadSweep(pair[1].Text,pair[1]==z1);
                        pair[0].Text=Numbers.Exact(center ? (a+b)/2 : a-scale*b);
                        pair[1].Text=Numbers.Exact(center ? (b-a)/(2*scale) : a+scale*b);
                    }
                    catch (InvalidDataException) { pair[0].Text=pair[1].Text=""; }
                }
                centered=center;
                update();
            });
            var load = new Button { Content = "Load gain, offset, weight CSV…", Margin = new Thickness(0,6,0,6) };
            load.Click += delegate {
                var file = new OpenFileDialog { Title = "Import ensemble", Filter = "CSV|*.csv;*.txt" };
                if (file.ShowDialog() != true) return;
                Try(() => {
                    using (var reader = File.OpenText(file.FileName)) s.Custom = ReadMembers(reader);
                    update();
                });
            };
            form.Add(load);
            var note = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,6,0,0) };
            form.Add(note);
            update = () => {
                bool grid = s.Sweep == Sweep.Grid, both = grid || s.Sweep == Sweep.Paired;
                global.Visibility = Shown(s.Sweep != Sweep.Single && s.Sweep != Sweep.Detuning);
                ((Panel)entry.Parent).Visibility = Shown(s.Sweep!=Sweep.Single && s.Sweep!=Sweep.Custom);
                string spread=s.Gaussian ? " σ" : " ±";
                Action<TextBox,string> caption=(box,name)=>((TextBlock)((Panel)box.Parent).Children[0]).Text=name;
                caption(count, grid ? "Per axis" : "Members");
                caption(g0,centered ? "Gain center" : "Min gain");
                caption(g1,centered ? "Gain"+spread : "Max gain");
                caption(z0,centered ? "Offset center" : "Min offset");
                caption(z1,centered ? "Offset"+spread : "Max offset");
                ((Panel)count.Parent).Visibility = ((Panel)weight.Parent).Visibility =
                    Shown(s.Sweep != Sweep.Single && s.Sweep != Sweep.Custom);
                ((Panel)g0.Parent).Visibility = ((Panel)g1.Parent).Visibility = Shown(both || s.Sweep == Sweep.Rabi);
                ((Panel)z0.Parent).Visibility = ((Panel)z1.Parent).Visibility = Shown(both || s.Sweep == Sweep.Detuning);
                load.Visibility = Shown(s.Sweep == Sweep.Custom);
                note.Text = s.Sweep == Sweep.Paired ? "Pair 2–1024 evenly distributed ranks of gain and offset. Gaussian uses equal-weight quantiles within ±3σ." : grid ? "Choose 2–32 spins per axis. Open Final response to view a heatmap." :
                    s.Sweep == Sweep.Custom ? (s.Custom == null ? "Three columns with optional gain,offset,weight header." :
                        s.Custom.Length + " members loaded.") : s.Sweep == Sweep.Single ? "One spin with the specified field." :
                        "Choose 2–1024 spins. The mean follows the selected weights.";
                int n;
                if (grid && int.TryParse(count.Text, out n) && n >= 2 && n <= 32)
                    note.Text = n + " × " + n + " grid · " + (n*n) + " spins. Open Final response to view a heatmap.";
            };
            count.TextChanged += delegate { if (s.Sweep == Sweep.Grid) update(); };
            update();
            if (!form.Accept(() => {
                if (s.Sweep != Sweep.Single && s.Sweep != Sweep.Custom)
                {
                    s.Count = int.Parse(count.Text);
                    double width = s.Gaussian ? 3 : 1;
                    if (s.Sweep != Sweep.Detuning)
                    {
                        double a = ReadSweep(g0.Text,false), b = ReadSweep(g1.Text,false);
                        s.MinGain = centered ? a-width*b : a;
                        s.MaxGain = centered ? a+width*b : b;
                    }
                    if (s.Sweep != Sweep.Rabi)
                    {
                        double a = ReadSweep(z0.Text,true), b = ReadSweep(z1.Text,true);
                        s.MinOffset = centered ? a-width*b : a;
                        s.MaxOffset = centered ? a+width*b : b;
                    }
                }
                s.GlobalGain = global.IsChecked==true && s.Sweep!=Sweep.Detuning && s.Sweep!=Sweep.Single;
                s.Members();
            })) return;
            Submit(s, false, null);
        }
    }
}

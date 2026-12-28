using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using V = System.Windows.Media.Media3D.Vector3D;

namespace Bloch
{
    static class Numbers
    {
        public static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
        public static string Exact(double x) { return x.ToString("R", Invariant); }
        public static string Short(double x) { return x.ToString("G5", Invariant); }
        public static double Clamp(double n, double lo, double hi) { return Math.Max(lo, Math.Min(hi, n)); }

        public static double Read(string text, string field)
        {
            double value;
            if (!double.TryParse(text, NumberStyles.Float, Invariant, out value) ||
                double.IsNaN(value) || double.IsInfinity(value))
                throw new InvalidDataException(field + " needs a finite number. Use a decimal point.");
            return value;
        }

        public static double Range(double x, double lo, double hi, string field)
        {
            if (!(x >= lo && x <= hi))
                throw new InvalidDataException(field + " must be between " + Short(lo) + " and " + Short(hi) + ".");
            return x;
        }
    }

    enum Sampling { Hold, Linear }
    enum Stroke { Solid, Dashed, Points }
    enum Trail { History, Entire, Recent, None }
    enum Channel { Z, X, Y, Length, Separation, Angle, Theta, Phi, Bx, By, Bz, XYZ, RwaAngle }

    static class Channels
    {
        public static readonly Channel[] Fields = { Channel.Bx, Channel.By, Channel.Bz };
        public static bool IsField(this Channel c) { return c == Channel.Bx || c == Channel.By || c == Channel.Bz; }
        public static bool IsComparison(this Channel c) { return c == Channel.Separation || c == Channel.Angle; }
        public static bool IsDirection(this Channel c) { return c == Channel.Theta || c == Channel.Phi; }
    }

    // Each track owns one time grid. Edits and undo entries can share these immutable samples.
    sealed class Track
    {
        public const int Limit = 250000;
        readonly double[] times;
        readonly V[] samples;
        public int Count { get { return times.Length; } }
        public double Start { get { return times[0]; } }
        public double End { get { return times[Count - 1]; } }
        public double Peak { get; private set; }
        public V At(int index) { return samples[index]; }
        public double Time(int index) { return times[index]; }

        public Track(IEnumerable<double> t, IEnumerable<V> v)
        {
            times = t.ToArray();
            samples = v.ToArray();
            if (Count < 1 || Count > Limit || Count != samples.Length)
                throw new InvalidDataException("Expected 1 to " + Limit + " timestamped XYZ samples.");
            for (int i = 0; i < Count; i++)
            {
                Numbers.Range(times[i], -1e15, 1e15, "Time");
                if (i > 0 && times[i] <= times[i - 1])
                    throw new InvalidDataException("Time must increase strictly at sample " + (i + 1) + ".");
                Peak = Math.Max(Peak, Numbers.Range(samples[i].Length, 0, 1e12, "Vector length"));
            }
        }

        public int Index(double t)
        {
            int i = Array.BinarySearch(times, t);
            return i >= 0 ? i : Math.Max(0, ~i - 1);
        }

        public V Sample(double t, Sampling mode)
        {
            int i = Index(t);
            if (mode == Sampling.Hold || i + 1 == Count || t <= times[i]) return samples[i];
            double fraction = (t - times[i]) / (times[i + 1] - times[i]);
            return samples[i] + (samples[i + 1] - samples[i]) * fraction;
        }
    }

    sealed class Layer
    {
        public string Name;
        public Track Data;
        public SpinRun Run;
        public SpinStyle Members;
        public Gradient Gradient;
        public bool PinFinal, Forecast, FieldArrow, AxisGuide, ShowRwa;
        public bool ComparingRwa { get { return ShowRwa && Run != null && Run.Rwa != null; } }
        public SpinRun Pin;
        public int Inspect = -1;
        public int Member { get { return Run.Preview ? Run.Inspected : Inspect; } }
        public void SetRun(SpinRun run)
        {
            Run = run;
            if (!run.Preview && (Inspect >= run.Members.Length || run.Members.Length == 1)) Inspect = -1;
            Data = run.Mean;
            Sampling = Sampling.Linear;
        }
        public double Offset;
        public int Color;
        public int VectorColor { get { return Run!=null && Run.Sequence.Probe>1 ? (Color+Run.Sequence.Probe-1)%6 : Color; } }
        public Sampling Sampling = Sampling.Hold;
        public Stroke Stroke = Stroke.Solid;
        public Trail Trail = Trail.History;
        public bool Visible = true, Arrow = true, Tip = true;
        public double Width = 1, Scale = 1;
        public double Start { get { return Data.Start + Offset; } }
        public double End { get { return Data.End + Offset; } }
        public Layer Copy() { return (Layer)MemberwiseClone(); }

        // Offsets affect the timeline only. Snap round-trip errors at exact sample boundaries.
        public double Local(double t)
        {
            if (t <= Start) return Data.Start;
            if (t >= End) return Data.End;
            double local = t - Offset;
            int i = Data.Index(local);
            if (i + 1 < Data.Count && Data.Time(i + 1) + Offset == t) return Data.Time(i + 1);
            return local;
        }
        public V Value(double t) { return Run == null ? Data.Sample(Local(t), Sampling) : Run.Value(Local(t)); }

        // Reuse the same immutable display grid for trails, plots and exported frames.
        // Point marks always represent original sample times.
        Track pathSource, labPath;
        bool refined;
        double pathHz;
        // For long simulations, adjacent vertices can fall well inside a
        // single pixel. Keep the full time grid for playheads and plots.
        Track outlineSource, outline;
        double outlineScale;
        public Track TrailPath(ReferenceFrame frame, double zoom)
        {
            if (frame.Moving || Run == null || Data.Count < 10000 || Stroke == Stroke.Points) return Path(frame);
            double scale = Scale*Math.Max(1,Math.Ceiling(zoom));
            if (outlineSource == Data && outlineScale == scale) return outline;
            double dist = .0004 / scale;
            var times = new List<double>();
            var points = new List<V>();
            V last = new V();
            for (int i=0; i<Data.Count; ++i)
            {
                V p = Data.At(i);
                if (i>0 && i+1<Data.Count && (p-last).LengthSquared<dist*dist && !Run.FlipsAt(i) && !Run.FlipsAt(i+1)) continue;
                points.Add(p);
                times.Add(Data.Time(i));
                last = p;
            }
            outline = new Track(times,points);
            outlineSource = Data;
            outlineScale = scale;
            return outline;
        }

        public Track Path(ReferenceFrame frame)
        {
            if (!frame.Moving) return Data;
            bool refine = Sampling == Sampling.Linear && Stroke != Stroke.Points;
            if (Data != pathSource || pathHz != frame.Hz || refined != refine)
            {
                Func<double,V> sample = null;
                if (refine) sample = t => Run == null ? Data.Sample(t, Sampling.Linear) : Run.Value(t);
                labPath = frame.Path(Data, sample, Run != null);
                pathSource = Data;
                pathHz = frame.Hz;
                refined = refine;
            }
            return labPath;
        }

        public void Validate()
        {
            if (Run != null) Numbers.Range(Inspect, -1, Run.Members.Length-1, "Inspected spin");
            if (Run != null && (Data != Run.Mean || Run.Preview || Sampling != Sampling.Linear))
                throw new InvalidDataException("Finish simulating before using this result.");
            if (string.IsNullOrWhiteSpace(Name) || Name.Length > 100 || Name.Any(char.IsControl))
                throw new InvalidDataException("Choose a name of 1 to 100 characters.");
            Numbers.Range(Color, 0, 5, "Color");
            Numbers.Range(Width, .25, 4, "Stroke width");
            Numbers.Range(Scale, 1e-12, 1e6, "Display scale");
            Numbers.Range(Offset, -1e15, 1e15, "Time offset");
            for (int i = 1; i < Data.Count; ++i)
                if (Data.Time(i) + Offset <= Data.Time(i - 1) + Offset)
                    throw new InvalidDataException("This offset loses sample precision. Try a smaller offset.");
        }
    }

    struct Camera
    {
        public double Yaw, Pitch, Zoom;
        public Camera(double yaw, double pitch, double zoom) { Yaw = yaw; Pitch = pitch; Zoom = zoom; }
        public static Camera Home { get { return new Camera(.61, .40, 1); } }

        public void Validate()
        {
            Numbers.Range(Zoom, 1e-18, 8, "Zoom");
            Numbers.Range(Pitch, -Math.PI / 2, Math.PI / 2, "Elevation");
            Numbers.Range(Yaw, -1e6, 1e6, "Azimuth");
        }

        public static Camera Between(Camera a, Camera b, double u)
        {
            double turn = Math.IEEERemainder(b.Yaw - a.Yaw, 2 * Math.PI);
            return new Camera(a.Yaw + turn * u, a.Pitch + (b.Pitch - a.Pitch) * u,
                Numbers.Clamp(a.Zoom * Math.Pow(b.Zoom / a.Zoom, u), 1e-18, 8));
        }
    }

    sealed class Figure
    {
        public const int MaxLayers = 16;
        public List<Layer> Layers = new List<Layer>();
        public int Selected;
        public Layer Active { get { return Layers[Selected]; } }
        public Camera View = Camera.Home;
        public ReferenceFrame Frame = new ReferenceFrame(false, 1);
        public SortedList<double, Camera> Keys = new SortedList<double, Camera>();
        public bool Ease = true;
        public bool Axes = true, Labels = true, Equator = true, Grid, Projection, Angles, Dark, Minimal;
        public int Theme
        {
            get { return (Minimal ? 2 : 0) + (Dark ? 1 : 0); }
            set { Minimal = value >= 2; Dark = value % 2 != 0; }
        }
        public bool Demo;
        // Transient presentation/export options. 1 puts the program below the sphere, 2 in a corner.
        public int WavePlacement;
        public double Time;
        public double Start { get { return Layers.Min(x => x.Start); } }
        public double End { get { return Layers.Max(x => x.End); } }
        public double Duration { get { return End - Start; } }
        public List<Channel> Plots = new List<Channel>();
        // Duration describes the scientific time axis. PlaybackSeconds is wall time.
        // A null override follows the source range as layers are added or shifted.
        public double? RunSeconds;
        public double PlaybackSeconds { get { return Duration == 0 ? 0 : RunSeconds ?? Duration; } }
        public bool Loop = true;
        public void Seek(double t)
        {
            Time = Numbers.Clamp(t, Start, End);
            if (Keys.Count > 0) View = CameraAt(Time);
        }

        public Camera CameraAt(double t)
        {
            if (Keys.Count == 0) return View;
            int right = 0;
            while (right < Keys.Count && Keys.Keys[right] < t) right++;
            if (right == Keys.Count) return Keys.Values[right - 1];
            if (right == 0 || Keys.Keys[right] == t) return Keys.Values[right];
            double start = Keys.Keys[right - 1];
            double u = (t - start) / (Keys.Keys[right] - start);
            if (Ease) u = u * u * (3 - 2 * u);
            return Camera.Between(Keys.Values[right - 1], Keys.Values[right], u);
        }

        public void Orbit()
        {
            if (Duration <= 0) throw new InvalidDataException("An orbit requires a time range.");
            Keys.Clear();
            Ease = false;
            for (int i = 0; i <= 4; i++)
            {
                double at = i == 4 ? End : Start + Duration * (i / 4.0);
                Keys[at] = new Camera(View.Yaw + i * Math.PI / 2, View.Pitch, View.Zoom);
            }
            Seek(Start);
        }

        public Figure Copy()
        {
            var copy = (Figure)MemberwiseClone();
            copy.Layers = Layers.Select(x => x.Copy()).ToList();
            copy.Keys = new SortedList<double, Camera>(Keys);
            copy.Plots = new List<Channel>(Plots);
            return copy;
        }

        // Changing the shared frequency can affect both the selected sequence
        // and any other simulated or pinned waveforms in the same figure.
        public void SyncDrives()
        {
            foreach (var l in Layers.Where(l => l.Run != null))
            {
                var run = l.Run.AtFrequency(Frame.Hz);
                if (run != l.Run) l.SetRun(run);
                if (l.Pin != null) l.Pin = l.Pin.AtFrequency(Frame.Hz);
            }
        }

        public void Validate()
        {
            if (Layers.Count < 1 || Layers.Count > MaxLayers || Selected < 0 || Selected >= Layers.Count)
                throw new InvalidDataException("A figure needs 1 to " + MaxLayers + " trajectories and a valid selection.");
            foreach (var layer in Layers)
            {
                layer.Validate();
                if ((layer.Run != null && layer.Run.Sequence.FrequencyDependent && layer.Run.LarmorHz != Frame.Hz) ||
                    (layer.Pin != null && layer.Pin.Sequence.FrequencyDependent && layer.Pin.LarmorHz != Frame.Hz))
                    throw new InvalidDataException("Recalculate the drive at the selected Larmor frequency.");
                // Even an extremely fast carrier can be inspected at a single
                // timestamp. Only curves need a grid resolving the whole run.
                if (!layer.Visible) continue;
                if (layer.Run != null && Plots.Any(c => c.IsField())) Frame.CheckFields(layer.Run.Sequence);
                if (!Frame.Moving) continue;
                if (layer.Sampling == Sampling.Linear && layer.Stroke != Stroke.Points &&
                    ((layer.Trail != Trail.None && !Frame.Nearby(layer.Run)) || Plots.Any(c => !c.IsField() && c != Channel.RwaAngle)))
                    Frame.CheckGrid(layer.Data,layer.Run != null);
            }
            if (Plots.Distinct().Count() != Plots.Count || Plots.Any(c => !Enum.IsDefined(typeof(Channel), c)))
                throw new InvalidDataException("Choose each plot at most once.");
            View.Validate();
            foreach (var key in Keys)
            {
                Numbers.Range(key.Key, -2e15, 2e15, "Keyframe time");
                key.Value.Validate();
            }
            Numbers.Range(Time, Start, End, "Playhead");
            if (RunSeconds.HasValue && (!(RunSeconds.Value > 0) || double.IsInfinity(RunSeconds.Value)))
                throw new InvalidDataException("Duration must be a positive number of seconds.");
        }

        public static double Measure(Channel c, V a, V b)
        {
            switch (c)
            {
                case Channel.X: return a.X;
                case Channel.Y: return a.Y;
                case Channel.Z: return a.Z;
                case Channel.Length: return a.Length;
                case Channel.Theta: return new PolarAngles(a).Theta * 180 / Math.PI;
                case Channel.Phi: return new PolarAngles(a).Phi * 180 / Math.PI;
                case Channel.Separation: return (a - b).Length;
                case Channel.Angle:
                    if (a.Length == 0 || b.Length == 0) return double.NaN;
                    return V.AngleBetween(a, b);
                default: throw new ArgumentException("Control fields require a simulated trajectory.");
            }
        }
    }
}

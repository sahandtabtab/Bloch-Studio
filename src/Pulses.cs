using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using V = System.Windows.Media.Media3D.Vector3D;

namespace Bloch
{
    // Values stay in seconds and radians per second throughout the solver.
    static class Quantity
    {
        public const double Turn = 2 * Math.PI;
        const string Prefix = "pnµm kMGT";
        static readonly Regex Input = new Regex(@"^([+\-]?(?:\d+\.?\d*|\.\d+)(?:[eE][+\-]?\d+)?)\s*([pnµumkMGT]?)(Hz|s|rad/s)?$");

        public static string Format(double value, string unit, int digits = 6)
        {
            int i = value == 0 ? 4 : (int)Numbers.Clamp(4 + Math.Floor(Math.Log10(Math.Abs(value)) / 3), 0, 8);
            double x = value / Math.Pow(1000, i - 4);
            return x.ToString("G" + digits, Numbers.Invariant) + " " + (i == 4 ? "" : Prefix[i].ToString()) + unit;
        }

        public static string Hz(double rate) { return Format(rate / Turn, "Hz"); }
        public static double Read(string text, string unit, double bare = 1)
        {
            var match = Input.Match(text.Trim().Replace('μ','µ').Replace('−','-'));
            if (!match.Success || (match.Groups[3].Success && match.Groups[3].Value != unit))
                throw new InvalidDataException("Enter a number in " + unit + " or include a compatible unit.");
            string prefix = match.Groups[2].Value.Replace('u','µ');
            double scale = prefix.Length > 0 ? Math.Pow(1000, Prefix.IndexOf(prefix[0]) - 4) :
                match.Groups[3].Success ? 1 : bare;
            return Numbers.Read(match.Groups[1].Value, unit) * scale;
        }

        public static double UnitOf(string displayed, string unit)
        {
            int i = displayed.LastIndexOf(' ');
            return i < 0 ? 1 : Read("1" + displayed.Substring(i), unit);
        }

        public static double Angular(string text, string previous)
        {
            text = text.Trim();
            if (text.Contains("pi") || text.Contains("π")) return Editor.ParseRate(text, "Angular frequency");
            if (text.EndsWith("rad/s", StringComparison.Ordinal)) return Read(text, "rad/s");
            return Read(text, "Hz", previous.EndsWith("Hz", StringComparison.Ordinal) ? UnitOf(previous, "Hz") : 1 / Turn) * Turn;
        }
    }

    sealed partial class Sequence
    {
        public bool SeparateY, Hertz, GlobalGain;
        public double Y = 2000 * Math.PI;
        public int Hidden, Muted;
        // -1 uses the stored magnetization. 0 shows the triad. 1..3 isolate Z, X or Y.
        public int Probe = -1;
        public static readonly V[] Inputs = { new V(0,0,1), new V(1,0,0), new V(0,1,0) };
        public V StartVector { get { return Probe < 0 ? Initial : Inputs[Math.Max(0, Probe-1)]; } }
        public double Gain(int k) { return k == 2 && !Linked ? Z : k == 1 && SeparateY ? Y : XY; }
        public V Physical(V v) { return new V(v.X * XY, v.Y * Gain(1), v.Z * Gain(2)); }
        V Relative(V v)
        {
            if (XY == 0 || Gain(1) == 0 || Gain(2) == 0)
                throw new InvalidDataException("Use nonzero channel frequencies for this shape.");
            return new V(v.X / XY, v.Y / Gain(1), v.Z / Gain(2));
        }
        // Calibration edits also scale the programmed row in the absolute views.
        // Unit conversion itself preserves the physical pulse.
        public void Recalibrate(Action<Sequence> change)
        {
            var old = Copy();
            change(this);
            Validate();
            if (Normalized) return;
            var ratio = new double[3];
            for (int k=0; k<3; k++)
                ratio[k] = old.Gain(k)==0 ? 1 : Gain(k)/old.Gain(k);
            Input = Transform(Input, v=>new V(v.X*ratio[0],v.Y*ratio[1],v.Z*ratio[2]));
            ExpandRange();
        }

        public void ExpandRange()
        {
            double floor = Limit;
            if (Input.Peak>0) FitRange();
            Limit = Math.Max(floor, Limit);
        }
        public double Display(double x) { return Hertz && !Normalized ? x / Quantity.Turn : x; }
        public string Amplitude(double x)
        {
            return Normalized ? Numbers.Short(x) : Hertz ? Quantity.Hz(x) : Numbers.Short(x) + " rad/s";
        }

        // Reproducible stratification. Pair offset ranks with a coprime stride so
        // both marginals are covered without allocating a Cartesian product.
        V[] PairedMembers()
        {
            int stride = (int)Math.Round(Count * .61803399);
            for (;; stride++)
            {
                int a = Count, b = stride;
                while (b > 0) { int tmp = a % b; a = b; b = tmp; }
                if (a == 1) break;
            }
            var fractions = new double[Count];
            for (int j = 0; j < Count; j++)
            {
                if (!Gaussian) { fractions[j] = (double)j / (Count - 1); continue; }
                // Invert the CDF of a normal truncated to the specified ±3σ range.
                double p = (j + .5) / Count;
                double lo = -3, hi = 3;
                for (int k = 0; k < 36; k++)
                {
                    double x = (lo + hi) / 2;
                    if (NormalArea(x) < (2*p - 1) * NormalArea(3)) lo = x;
                    else hi = x;
                }
                fractions[j] = .5 + (lo + hi) / 12;
            }
            return Enumerable.Range(0,Count).Select(i => new V(
                MinGain + (MaxGain - MinGain) * fractions[i],
                MinOffset + (MaxOffset - MinOffset) * fractions[(i * stride) % Count], 1)).ToArray();
        }

        static double NormalArea(double x)
        {
            double sum = x, term = x;
            for (int k = 1; k <= 34; k++)
            {
                term *= -x*x / (2*k);
                sum += term / (2*k+1);
            }
            return sum;
        }

        public static readonly string[] Shapes = { "Rectangular π", "Raised cosine π", "Gaussian", "Sinc",
            "Rotating transverse", "Chirped", "Composite XYX" };
        public static Sequence Inversion(bool raised)
        {
            var s = new Sequence { XY = 10000 * Quantity.Turn, Y = 10000 * Quantity.Turn, Z = 10000 * Quantity.Turn };
            s.Input = new Track(Enumerable.Range(0,257).Select(i => i * (raised ? 1.5e-6 : 50e-6) / 256), new V[257]);
            s.ApplyShape(raised ? 1 : 0);
            return s;
        }

        public void ApplyShape(int shape)
        {
            double a = Math.PI / Duration;
            int n = Input.Count - 1;
            if (shape == 1 && n < 2) throw new InvalidDataException("Use at least three timestamps for a raised cosine.");
            var v = new V[n+1];
            for (int i = 0; i < n; ++i)
            {
                double u = (i + .5) / n, x = u - .5, q = 8 * Math.PI * x;
                switch (shape)
                {
                    case 0: v[i].X = a; break;
                    case 1: v[i].X = a * (1 - Math.Cos(Quantity.Turn * u)); break;
                    case 2: v[i].X = 3 * a * Math.Exp(-28 * x * x); break;
                    case 3: v[i].X = 4 * a * (q == 0 ? 1 : Math.Sin(q)/q); break;
                    case 4: case 5:
                        double phase = shape == 4 ? Quantity.Turn * u : q * x;
                        v[i] = new V(Math.Cos(phase), -Math.Sin(phase), 0) * (shape == 4 ? a : 3*a);
                        break;
                    case 6: v[i] = Inputs[Math.Abs(x) > .25 ? 1 : 2] * (2*a); break;
                    default: throw new ArgumentOutOfRangeException("shape");
                }
                if (Normalized) v[i] = Relative(v[i]);
            }
            v[n] = v[n-1];
            var times = Enumerable.Range(0,n+1).Select(i => i == n ? Input.End : Input.Start + Duration*i/n);
            Input = new Track(times, v);
            Mode = Sampling.Hold;
            FitRange();
            if (Normalized) Limit = Math.Max(1, Limit);
        }
    }

    enum PulseEdit { Scale, Reverse, Invert, Smooth, Clear }

    static class PulseTools
    {
        public static Track Change(Sequence s, PulseEdit operation, int row, double factor)
        {
            var source = s.Input;
            int n = source.Count;
            bool all = row < 0;
            if (operation == PulseEdit.Reverse)
            {
                // Reflect interval boundaries too. A held value belongs to the interval
                // on its right, so a plain reversal of the sample array is incorrect.
                var times = new SortedSet<double>();
                for (int i = 0; i < n; ++i)
                {
                    if (!all) times.Add(source.Time(i));
                    double t = i == 0 ? source.End : i == n-1 ? source.Start : source.Start + (source.End-source.Time(i));
                    int j = source.Index(t);
                    double eps = s.Duration * 1e-13;
                    if (Math.Abs(t-source.Time(j)) < eps) t = source.Time(j);
                    else if (j+1 < n && Math.Abs(t-source.Time(j+1)) < eps) t = source.Time(j+1);
                    times.Add(t);
                }
                var grid = times.ToArray();
                return new Track(grid, grid.Select((t,i) => {
                    double u = s.Mode == Sampling.Hold && i+1 < grid.Length ? (t+grid[i+1])/2 : t;
                    V v = source.Sample(source.Start + (source.End-u), s.Mode);
                    if (all) return v;
                    V keep = source.Sample(t,s.Mode);
                    WaveStroke.Put(ref keep, row, WaveStroke.Get(v,row));
                    return keep;
                }));
            }
            var result = source;
            for (int k = 0; k < 3; ++k)
            {
                if (!all && k != row) continue;
                if (operation == PulseEdit.Clear || operation == PulseEdit.Smooth)
                    result = WaveStroke.Process(result, k, operation == PulseEdit.Smooth);
                else result = Sequence.Transform(result, v => {
                    WaveStroke.Put(ref v, k, WaveStroke.Get(v,k) * (operation == PulseEdit.Invert ? -1 : factor));
                    return v;
                });
            }
            return result;
        }

        public static Track Set(Track data, int index, V value)
        {
            var rows = Enumerable.Range(0, data.Count);
            return new Track(rows.Select(data.Time), rows.Select(i => i == index ? value : data.At(i)));
        }

        public static double Snap(double value, double step, double limit, int direction = 0)
        {
            if (step <= 0) return Numbers.Clamp(value, -limit, limit);
            double levels = Math.Floor(limit / step + 1e-10);
            double n = value / step;
            double next = direction > 0 ? Math.Floor(n+1e-10)+1 : direction < 0 ?
                Math.Ceiling(n-1e-10)-1 : Math.Round(n, MidpointRounding.AwayFromZero);
            return Numbers.Clamp(next, -levels, levels)*step;
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using V = System.Windows.Media.Media3D.Vector3D;

namespace Bloch
{
    enum Sweep { Single, Rabi, Detuning, Grid, Custom, Paired }
    enum SpinStyle { Vectors, Tips, Mean, Fan }
    enum Gradient { Offset, Amplitude }

    // X and Y share an RF calibration. Detuning is always an additive angular frequency.
    // A member stores (RF gain, additional offset in rad/s, weight).
    sealed partial class Sequence
    {
        public Track Input;
        public V Initial = new V(0, 0, 1);
        public bool Normalized = true, Linked = true, Gaussian, PositiveHamiltonian;
        public double XY = 2000 * Math.PI, Z = 2000 * Math.PI, Detuning;
        public double Limit = 1;
        public Sampling Mode = Sampling.Hold;
        public Sweep Sweep;
        public int Count = 41;
        public double MinGain = .8, MaxGain = 1.2, MinOffset = -5000, MaxOffset = 5000;
        public V[] Custom;
        public double Duration { get { return Input.End - Input.Start; } }
        public Sequence Copy() { return (Sequence)MemberwiseClone(); }

        public static Sequence Example(int example)
        {
            var s = new Sequence();
            // One millisecond, with edges aligned to the 2.5 microsecond grid.
            var times = new double[401];
            var values = new V[times.Length];
            for (int i = 0; i < times.Length; ++i)
            {
                times[i] = .001 * i / 400;
                if (example == 1 && i >= 100 && i < 300) values[i].X = 1;
                if (example == 2 && i >= 20 && i < 120) values[i].Y = 1;
                if (example == 3 && i >= 190 && i < 210) values[i].X = 1;
            }
            if (example == 2 || example == 3)
            {
                s.Sweep = Sweep.Detuning;
                if (example == 3)
                {
                    s.Initial = new V(1, 0, 0);
                    s.XY = s.Z = Math.PI / .00005;
                    s.MinOffset = -8000;
                    s.MaxOffset = 8000;
                }
            }
            s.Input = new Track(times, values);
            return s;
        }

        public V Calibrate(V u)
        {
            if (Normalized) u = Physical(u);
            if ((Muted & 1) != 0) u.X = 0;
            if ((Muted & 2) != 0) u.Y = 0;
            if ((Muted & 4) != 0) u.Z = 0;
            u.Z += Detuning;
            return u;
        }

        public void ConvertUnits(bool normalized)
        {
            if (Normalized == normalized) return;
            if (normalized && XY == 0) XY = 1;
            if (normalized && Z == 0) Z = 1;
            if (normalized && Y == 0) Y = 1;
            Input = Transform(Input, normalized ? (Func<V,V>)Relative : Physical);
            Normalized = normalized;
            FitRange();
        }

        public static Track Transform(Track input, Func<V, V> convert)
        {
            var rows = Enumerable.Range(0, input.Count);
            return new Track(rows.Select(input.Time), rows.Select(i => convert(input.At(i))));
        }

        public void FitRange()
        {
            Limit = 0;
            for (int i = 0; i < Input.Count; i++)
            {
                var v = Input.At(i);
                Limit = Math.Max(Limit, Math.Max(Math.Abs(v.X), Math.Max(Math.Abs(v.Y), Math.Abs(v.Z))));
            }
            if (Limit == 0) Limit = Normalized ? 1 : Math.Max(1, XY);
        }

        public V[] Members()
        {
            if (Sweep == Sweep.Single) return new[] { new V(1, 0, 1) };
            if (Sweep == Sweep.Custom)
            {
                if (Custom == null || Custom.Length == 0 || Custom.Length > 1024)
                    throw new InvalidDataException("Supply 1 to 1024 ensemble members.");
                foreach (var v in Custom)
                {
                    Numbers.Range(v.X, 0, 1e6, "RF gain");
                    Numbers.Range(v.Y, -1e12, 1e12, "Offset");
                    Numbers.Range(v.Z, 0, 1e12, "Weight");
                }
                if (Custom.Sum(v => v.Z) <= 0) throw new InvalidDataException("At least one weight must be positive.");
                return Custom;
            }
            Numbers.Range(Count, 2, Sweep == Sweep.Grid ? 32 : 1024, "Sample count");
            Numbers.Range(MinGain, 0, 1e6, "Minimum RF gain");
            Numbers.Range(MaxGain, MinGain, 1e6, "Maximum RF gain");
            Numbers.Range(MinOffset, -1e12, 1e12, "Minimum offset");
            Numbers.Range(MaxOffset, MinOffset, 1e12, "Maximum offset");
            if ((Sweep != Sweep.Detuning && MinGain == MaxGain) || (Sweep != Sweep.Rabi && MinOffset == MaxOffset))
                throw new InvalidDataException("The sweep endpoints must be different.");
            if (Sweep == Sweep.Paired) return PairedMembers();
            int nx = Sweep == Sweep.Detuning ? 1 : Count, ny = Sweep == Sweep.Rabi ? 1 : Count;
            var members = new V[nx * ny];
            for (int y = 0; y < ny; ++y)
            for (int x = 0; x < nx; ++x)
            {
                double u = nx == 1 ? .5 : (double)x / (nx - 1), v = ny == 1 ? .5 : (double)y / (ny - 1);
                double weight = Gaussian ? Math.Exp(-18 * ((u - .5) * (u - .5) + (v - .5) * (v - .5))) : 1;
                members[y * nx + x] = new V(nx == 1 ? 1 : MinGain + u * (MaxGain - MinGain),
                    ny == 1 ? 0 : MinOffset + v * (MaxOffset - MinOffset), weight);
            }
            return members;
        }

        public void Validate()
        {
            if (Input == null || Input.Count < 2) throw new InvalidDataException("Supply at least two control times.");
            if (!Enum.IsDefined(typeof(DriveModel), Drive) || !Enum.IsDefined(typeof(Integration), Accuracy))
                throw new InvalidDataException("Unknown drive model or integration accuracy.");
            Numbers.Range(CarrierHz, -1e12, 1e12, "Carrier frequency");
            Numbers.Range(PhaseDegrees, -360000, 360000, "Carrier phase");
            Numbers.Range(Probe, -1, 3, "Probe");
            if (Probe >= 0 && Sweep != Sweep.Single) throw new InvalidDataException("Probes require a single field.");
            Numbers.Range(Hidden, 0, 7, "Hidden channels");
            Numbers.Range(Muted, 0, 7, "Muted channels");
            Numbers.Range(Y, 0, 1e12, "Y calibration");
            Numbers.Range(Initial.Length, 0, 1e6, "Initial magnitude");
            Numbers.Range(XY, 0, 1e12, "RF calibration");
            Numbers.Range(Z, 0, 1e12, "Z calibration");
            Numbers.Range(Detuning, -1e12, 1e12, "Detuning");
            Numbers.Range(Limit, 1e-15, 1e12, "Drawing range");
        }
    }

    // Immutable once published to a figure. The path grid resolves the Hamiltonian,
    // independently of preview cadence, camera movement and encoder frame rate.
    sealed partial class SpinRun
    {
        public readonly Sequence Sequence;
        public readonly V[] Members;
        public readonly Track Mean;
        public readonly int Reused;
        public readonly bool Preview;
        readonly V[][] paths;
        readonly int stride;
        public long StoredSamples { get { return (long)paths.Length * paths[0].Length; } }
        readonly V[] fields, starts;
        readonly double total;
        readonly double minGain, minOffset, gainRange, offsetRange;

        public double Position(int index, Gradient gradient)
        {
            V m = Members[index];
            return gradient == Gradient.Amplitude ?
                (gainRange == 0 ? .5 : (m.X - minGain) / gainRange) :
                (offsetRange == 0 ? .5 : (m.Y - minOffset) / offsetRange);
        }

        V Field(V b, V m)
        {
            double z = Sequence.GlobalGain ? (b.Z - Sequence.Detuning) * m.X + Sequence.Detuning : b.Z;
            return new V(m.X * b.X, m.X * b.Y, z + m.Y);
        }

        // H / hbar = -b dot sigma / 2, so dM/dt = M cross b.
        public static V Rotate(V v, V b, double dt)
        {
            double rate = b.Length;
            if (rate == 0 || dt == 0) return v;
            V n = b / rate;
            double a = rate * dt, c = Math.Cos(a);
            return v * c + V.CrossProduct(v, n) * Math.Sin(a) + n * ((1 - c) * V.DotProduct(n, v));
        }

        V Advance(V v, int i, int member, double start, double dt, double fraction = 1, V[] prepared = null)
        {
            if (modulation != 0 || Sequence.PhaseDegrees != 0 || Sequence.Drive == DriveModel.Linear)
                return Evolve(Propagator.Identity, i, member, start, dt, fraction, prepared).Apply(v);
            V field = fraction == 1 ? fields[i] : starts[i] + (fields[i] - starts[i])*fraction;
            return Rotate(v, Field(field, Members[member]), Sequence.PositiveHamiltonian ? -dt : dt);
        }

        public SpinRun(Sequence input, SpinRun prior = null, bool preview = false, CancellationToken token = default(CancellationToken), int inspect = -1,
            double larmorHz = ReferenceFrame.DefaultHz)
        {
            Sequence = input.Copy();
            Sequence.Validate();
            LarmorHz = Numbers.Range(larmorHz, -1e12, 1e12, ReferenceFrame.FrequencyLabel);
            modulation = Sequence.Modulation(LarmorHz, false);
            int precision = preview ? 1 : 1 << (int)Sequence.Accuracy;
            stepsPerCycle = preview ? 12 : 24 * precision;
            if (modulation * Math.Max(Math.Abs(input.Input.Start), Math.Abs(input.Input.End)) > 1e12)
                throw new InvalidDataException("Carrier phase loses precision. Use timestamps closer to zero.");
            Members = Sequence.Members();
            Preview = preview;
            Inspected = inspect < Members.Length ? inspect : -1;
            int previewSize = modulation * Sequence.Duration > 1000 ? 5 : 29;
            if (preview && Members.Length > previewSize)
            {
                var all = Members;
                var ids = Enumerable.Range(0, previewSize).Select(i => i * (all.Length - 1) / (previewSize-1)).ToList();
                if (Inspected >= 0 && !ids.Contains(Inspected)) ids.Add(Inspected);
                if (!ids.Any(i => all[i].Z > 0)) ids.Add(Array.FindIndex(all, m => m.Z > 0));
                Inspected = ids.IndexOf(Inspected);
                Members = ids.Select(i => all[i]).ToArray();
            }
            total = Members.Sum(m => m.Z);
            minGain = Members.Min(m => m.X);
            minOffset = Members.Min(m => m.Y);
            gainRange = Members.Max(m => m.X) - minGain;
            offsetRange = Members.Max(m => m.Y) - minOffset;
            var control = WithMidpoint(Sequence.Input);
            long work = 0;
            var times = new List<double> { control.Start };
            var steps = new List<V>();
            var left = new List<V>();
            int limit = modulation == 0 ? Math.Min(Track.Limit,1600000 / Members.Length) : Track.Limit;
            double min = Members.Min(m => m.X);
            double gain = Members.Max(m => m.X);
            double detune = Members.Max(m => Math.Abs(m.Y));
            for (int i = 1; i < control.Count; ++i)
            {
                token.ThrowIfCancellationRequested();
                V a = Sequence.Calibrate(control.At(i - 1));
                V b = Sequence.Mode == Sampling.Linear ? Sequence.Calibrate(control.At(i)) : a;
                double start = control.Time(i - 1), end = control.Time(i), dt = end - start;
                V bound = new V(gain, 0, 0);
                var low = new V(min, 0, 0);
                double rate = Math.Max(Math.Max(Field(a, bound).Length, Field(b, bound).Length),
                    Math.Max(Field(a, low).Length, Field(b, low).Length)) + detune;
                if (Sequence.Drive == DriveModel.Linear)
                    rate += gain * Math.Max(Math.Sqrt(a.X*a.X+a.Y*a.Y), Math.Sqrt(b.X*b.X+b.Y*b.Y));
                Peak = Math.Max(Peak, rate);
                // Midpoint rotations for ramps. Bound the angle per step as well
                // as the integrated change in field over one subinterval.
                double count = Math.Max(rate * dt / .05, Math.Sqrt((Field(b, bound) - Field(a, bound)).Length * dt / .001));
                count = Math.Max(count * precision, 200 * dt / Sequence.Duration);
                double cycles = Transverse(a,b) ? modulation * dt : 0;
                // Keep the output and integration grids separate. Do not spend
                // carrier steps on free precession between short pulses.
                count = Math.Max(count, cycles * (preview ? 4 : 8));
                if (!(count <= limit - times.Count))
                    throw new InvalidDataException("This run needs too many spin samples. Reduce the field, duration, samples or ensemble size.");
                int n = Math.Max(1, (int)Math.Ceiling(count));
                work += (n + (long)Math.Ceiling(cycles*stepsPerCycle)) * Members.Length;
                if (work > 32000000)
                    throw new InvalidDataException("Too many integration steps. Shorten the drive or reduce ensemble size or accuracy.");
                for (int k = 1; k <= n; ++k)
                {
                    times.Add(k == n ? end : start + dt * ((double)k / n));
                    left.Add(a + (b - a) * ((double)(k - 1) / n));
                    steps.Add(a + (b - a) * ((k - .5) / n));
                }
            }
            if (Sequence.IdealPi) flipIndex = times.IndexOf(Sequence.Midpoint);
            fields = steps.ToArray();
            starts = left.ToArray();
            // For many spins, keep every mean sample and a bounded number of
            // states per spin. Recover intermediate states by the same rotations.
            stride = Math.Max(1,(int)Math.Ceiling((double)fields.Length/(1600000/Members.Length-2)));
            if (prior != null && stride == prior.stride && Compatible(prior) && Sequence.PositiveHamiltonian == prior.Sequence.PositiveHamiltonian &&
                Sequence.StartVector == prior.Sequence.StartVector &&
                Sequence.GlobalGain == prior.Sequence.GlobalGain &&
                (!Sequence.GlobalGain || Sequence.Detuning == prior.Sequence.Detuning) && Members.SequenceEqual(prior.Members) &&
                times[0] == prior.Mean.Start)
            {
                while (Reused < fields.Length && Reused < prior.fields.Length &&
                    times[Reused + 1] == prior.Mean.Time(Reused + 1) && fields[Reused] == prior.fields[Reused] &&
                    starts[Reused] == prior.starts[Reused]) ++Reused;
            }
            Reused -= Reused % stride;
            paths = new V[Members.Length][];
            var mean = new V[times.Count];
            var current = new V[Members.Length];
            for (int i = 0; i < Reused; i++) mean[i] = prior.Mean.At(i);
            for (int j = 0; j < Members.Length; ++j)
            {
                var path = paths[j] = new V[(fields.Length+stride-1)/stride+1];
                path[0] = Sequence.StartVector;
                if (Reused > 0) Array.Copy(prior.paths[j], path, Reused/stride + 1);
                current[j] = path[Reused/stride];
                mean[Reused] += current[j] * (Members[j].Z / total);
            }
            // All members share the carrier and the waveform, only gains and
            // offsets differ. Evaluate each quadrature once for the whole group.
            V[] prepared = modulation != 0 && Members.Length > 1 ? new V[2*(stepsPerCycle+1)] : null;
            for (int i=Reused; i<fields.Length; ++i)
            {
                if ((i & 63) == 0) token.ThrowIfCancellationRequested();
                double dt = times[i+1]-times[i];
                if (prepared != null && Transverse(starts[i],fields[i]))
                    Prepare(i,times[i],dt,prepared);
                for (int j=0; j<Members.Length; ++j)
                {
                    V v = Advance(current[j],i,j,times[i],dt,1,prepared);
                    current[j] = FlipsAt(i+1) ? new V(v.X,-v.Y,-v.Z) : v;
                    if ((i+1)%stride == 0 || i+1 == fields.Length)
                        paths[j][(i+stride)/stride] = current[j];
                    mean[i+1] += current[j] * (Members[j].Z / total);
                }
            }
            Mean = new Track(times, mean);
            if (Sequence.Drive == DriveModel.Linear)
            {
                var co = Sequence.Copy();
                co.Drive = DriveModel.Rwa;
                Rwa = new SpinRun(co, prior == null ? null : prior.Rwa, preview, token, inspect, LarmorHz);
            }
        }

        V Next(V v,int j,int i)
        {
            double start = Mean.Time(i);
            V end = Advance(v,i,j,start,Mean.Time(i+1)-start);
            return FlipsAt(i+1) ? new V(end.X,-end.Y,-end.Z) : end;
        }

        public V Spin(int j, int i, double t)
        {
            if (i == fields.Length) return Final(j);
            V v = paths[j][i/stride];
            for (int k=i-i%stride; k<i; k++) v = Next(v,j,k);
            double start = Mean.Time(i);
            if (t <= start) return v;
            return Advance(v, i, j, start, t-start, (t-start)/(Mean.Time(i+1)-start));
        }

        public V Final(int member) { return paths[member][paths[member].Length-1]; }

        public V Value(double t)
        {
            int i = Mean.Index(t);
            if (i == fields.Length || t <= Mean.Time(i)) return Mean.At(i);
            V v = new V();
            for (int j = 0; j < Members.Length; ++j) v += Spin(j, i, t) * (Members[j].Z / total);
            return v;
        }
    }
}

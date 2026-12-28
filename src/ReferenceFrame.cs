using System;
using System.Collections.Generic;
using System.IO;
using V = System.Windows.Media.Media3D.Vector3D;

namespace Bloch
{
    // One frame for all layers. The phase clock is the physical source timestamp,
    // before the layer's timeline offset and independent of the camera or playback.
    struct ReferenceFrame
    {
        public const double DefaultHz = 1e7;
        public const string FrequencyLabel = "ω₀/(2π) (Hz)";
        public readonly bool Lab;
        public readonly double Hz;
        public bool Moving { get { return Lab && Hz != 0; } }

        public ReferenceFrame(bool lab, double hz)
        {
            Lab = lab;
            Hz = Numbers.Range(hz, -1e12, 1e12, FrequencyLabel);
        }

        public V At(V v, double t)
        {
            if (!Moving) return v;
            double turns = Math.IEEERemainder(Hz * t, 1);
            if (turns == 0) return v;
            // Active Rz(-ω₀ t). Reduce whole turns before converting to radians.
            double angle = 2 * Math.PI * turns;
            double c = Math.Cos(angle), s = Math.Sin(angle);
            return new V(c * v.X + s * v.Y, c * v.Y - s * v.X, v.Z);
        }

        public V Value(Layer layer, double time)
        {
            if (!Moving) return layer.Value(time);
            double t = layer.Local(time);
            // Holding a measurement also holds the time at which it was measured.
            if (layer.Sampling == Sampling.Hold)
            {
                int i = layer.Data.Index(t);
                return At(layer.Data.At(i), layer.Data.Time(i));
            }
            return At(layer.Run == null ? layer.Data.Sample(t, Sampling.Linear) : layer.Run.Value(t), t);
        }

        public V Field(Sequence sequence, V input, double t)
        {
            var b = At(sequence.Calibrate(input), t);
            // For +b·σ/2 the same physical change of basis requires the opposite bias.
            if (Lab) b.Z += (sequence.PositiveHamiltonian ? -1 : 1) * 2 * Math.PI * Hz;
            return b;
        }

        public Track Fields(Sequence sequence)
        {
            var frame = this;
            var calibrated = Sequence.Transform(sequence.Input, v => frame.Field(sequence, v, 0));
            return Path(calibrated, t => calibrated.Sample(t, sequence.Mode));
        }

        // The integration and import grids can both be much slower than precession.
        // Retain their knots, subdividing each interval for smooth curves only.
        public bool Nearby(SpinRun run)
        {
            return run != null && Moving && (Math.Abs(Hz)*run.Sequence.Duration > 256 ||
                Math.Abs(Hz)*run.Sequence.Duration*PerTurn + run.Mean.Count > Track.Limit);
        }

        const int PerTurn = 64;
        int Steps(double dt)
        {
            return (int)Math.Max(1, Math.Ceiling(Math.Abs(Hz) * dt * PerTurn));
        }

        public void CheckGrid(Track source)
        {
            if (!Moving || source.Count == 1) return;
            // At large absolute timestamps adjacent phase samples can round to the same double.
            if (Math.Abs(Hz) * Math.Max(Math.Abs(source.Start), Math.Abs(source.End)) > 1e13)
                throw new InvalidDataException("Lab phase loses time precision. Use source timestamps closer to zero.");
            double turns = Math.Abs(Hz) * (source.End - source.Start);
            if (turns * PerTurn <= Track.Limit - source.Count) return;
            if (turns * PerTurn < Track.Limit)
            {
                long count = 1;
                for (int i = 1; i < source.Count; ++i)
                    count += Steps(source.Time(i) - source.Time(i - 1));
                if (count <= Track.Limit) return;
            }
            throw new InvalidDataException("The lab curve needs more than 250,000 points. Reduce the frequency or physical time span. To inspect exact vectors only, set Trail to Off and hide the plots.");
        }

        public Track Path(Track source, Func<double,V> interpolate)
        {
            if (!Moving) return source;
            if (interpolate != null) CheckGrid(source);
            var times = new List<double>(source.Count);
            var values = new List<V>(source.Count);
            for (int i = 0; i < source.Count; ++i)
            {
                double end = source.Time(i);
                if (i > 0 && interpolate != null)
                {
                    double start = source.Time(i - 1);
                    int n = Steps(end - start);
                    for (int j = 1; j < n; ++j)
                    {
                        double t = start + (end - start) * ((double)j / n);
                        times.Add(t);
                        values.Add(At(interpolate(t), t));
                    }
                }
                times.Add(end);
                values.Add(At(source.At(i), end));
            }
            return new Track(times, values);
        }
    }
}

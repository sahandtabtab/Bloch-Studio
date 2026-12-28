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
            return sequence.Driven(sequence.Calibrate(input), t, Hz, Lab);
        }

        public void CheckFields(Sequence sequence)
        {
            Density(sequence.Input, sequence.Modulation(Hz, Lab), true);
        }

        public Track Fields(Sequence sequence)
        {
            var frame = this;
            double rate = sequence.Modulation(Hz, Lab);
            return Grid(sequence.Input, rate, Density(sequence.Input,rate,true),
                (v,t) => frame.Field(sequence,v,t), t => sequence.Input.Sample(t, sequence.Mode));
        }

        // The integration and import grids can both be much slower than precession.
        // Retain their knots, subdividing each interval for smooth curves only.
        public bool Nearby(SpinRun run)
        {
            return run != null && Moving && (Math.Abs(Hz)*run.Sequence.Duration > 256 ||
                Math.Abs(Hz)*run.Sequence.Duration*PerTurn + run.Mean.Count > Track.Limit);
        }

        const int PerTurn = 64;
        static int Steps(double dt, double hz, int density)
        {
            return (int)Math.Max(1, Math.Ceiling(hz * dt * density - 1e-9));
        }

        public void CheckGrid(Track source, bool simulation = false)
        {
            if (Moving) Density(source,Math.Abs(Hz),simulation);
        }

        // Keep measured curves at their usual resolution. For dense simulation
        // plots, spend the available samples on the full interval, retaining
        // every solver knot and at least eight points per modulation cycle.
        static int Density(Track source, double hz, bool simulation)
        {
            if (hz == 0 || source.Count == 1) return 0;
            if (hz * Math.Max(Math.Abs(source.Start), Math.Abs(source.End)) > 1e13)
                throw new InvalidDataException("Phase loses time precision. Use source timestamps closer to zero.");
            double turns = hz * (source.End - source.Start);
            for (int n = PerTurn; n >= (simulation ? 8 : PerTurn); n /= 2)
            {
                if (turns*n <= Track.Limit - source.Count) return n;
                if (turns*n >= Track.Limit) continue;
                long count = 1;
                for (int i = 1; i < source.Count && count <= Track.Limit; ++i)
                    count += Steps(source.Time(i) - source.Time(i - 1),hz,n);
                if (count <= Track.Limit) return n;
            }
            throw new InvalidDataException("This curve needs more than 250,000 points. Reduce the frequency or physical time span. To inspect exact vectors only, hide plots and turn off long trails.");
        }

        public Track Path(Track source, Func<double,V> interpolate, bool simulation = false)
        {
            if (!Moving) return source;
            int density = interpolate == null ? 0 : Density(source,Math.Abs(Hz),simulation);
            return Grid(source,Math.Abs(Hz),density,At,interpolate);
        }

        static Track Grid(Track source, double hz, int density, Func<V,double,V> convert, Func<double,V> interpolate)
        {
            var times = new List<double>(source.Count);
            var values = new List<V>(source.Count);
            for (int i = 0; i < source.Count; ++i)
            {
                double end = source.Time(i);
                if (i > 0 && density != 0)
                {
                    double start = source.Time(i - 1);
                    int n = Steps(end - start,hz,density);
                    for (int j = 1; j < n; ++j)
                    {
                        double t = start + (end - start) * ((double)j / n);
                        times.Add(t);
                        values.Add(convert(interpolate(t), t));
                    }
                }
                times.Add(end);
                values.Add(convert(source.At(i), end));
            }
            return new Track(times, values);
        }
    }
}

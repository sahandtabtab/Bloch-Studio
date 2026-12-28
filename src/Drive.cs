using System;
using System.Linq;
using V = System.Windows.Media.Media3D.Vector3D;

namespace Bloch
{
    enum DriveModel { Circular, Linear, Rwa }
    enum Integration { Automatic, High, VeryHigh }

    sealed partial class Sequence
    {
        public DriveModel Drive = DriveModel.Circular;
        public Integration Accuracy = Integration.Automatic;
        public bool Resonant = true, IdealPi;
        public double CarrierHz = ReferenceFrame.DefaultHz, PhaseDegrees;
        public double Midpoint { get { return Input.Start + Duration * .5; } }
        public bool FrequencyDependent { get { return Drive == DriveModel.Linear || !Resonant; } }

        public static Sequence IdealEcho()
        {
            var s = Example(3);
            s.Input = Example(0).Input;
            s.IdealPi = true;
            return s;
        }

        // The editor supplies quadratures of the co-rotating drive. For the
        // linear coil the laboratory field is twice its X projection. Rotating
        // that field back adds the reflected (counter-rotating) quadrature.
        public double Modulation(double hz, bool lab)
        {
            double carrier = Resonant ? hz : CarrierHz;
            if (lab) return Math.Abs(carrier);
            return Drive == DriveModel.Linear ? Math.Abs(hz) + Math.Abs(carrier) : Math.Abs(carrier - hz);
        }

        static V Turn(V v, double turns)
        {
            if (turns == 0) return v;
            double angle = Quantity.Turn * Math.IEEERemainder(turns, 1);
            double c = Math.Cos(angle), s = Math.Sin(angle);
            return new V(c*v.X + s*v.Y, c*v.Y - s*v.X, v.Z);
        }

        public V Driven(V b, double t, double hz, bool lab)
        {
            double carrier = Resonant ? hz : CarrierHz;
            double phase = PhaseDegrees / 360;
            if (lab)
            {
                V field = Turn(b, carrier*t + phase);
                if (Drive == DriveModel.Linear) { field.X *= 2; field.Y = 0; }
                field.Z += (PositiveHamiltonian ? -1 : 1) * Quantity.Turn * hz;
                return field;
            }
            V co = Turn(b, (carrier - hz)*t + phase);
            if (Drive != DriveModel.Linear) return co;
            return co + Turn(new V(b.X, -b.Y, 0), -(carrier + hz)*t - phase);
        }
    }

    sealed partial class SpinRun
    {
        public readonly double LarmorHz;
        public readonly SpinRun Rwa;
        readonly double modulation;
        readonly int stepsPerCycle;
        readonly int flipIndex = -1;

        public SpinRun AtFrequency(double hz)
        {
            return LarmorHz == hz || !Sequence.FrequencyDependent ? this : new SpinRun(Sequence, larmorHz: hz);
        }

        public double RwaAngle(double time)
        {
            return Rwa == null ? double.NaN : Figure.Measure(Channel.Angle, Value(time), Rwa.Value(time));
        }

        // An ideal pulse is a zero-duration unitary, applied after the free
        // interval ending at the midpoint. The sample at the event is post-pulse.
        public bool FlipsAt(int i) { return i == flipIndex && i >= 0; }

        Track WithMidpoint(Track input)
        {
            if (!Sequence.IdealPi) return input;
            if (Sequence.Midpoint <= input.Start || Sequence.Midpoint >= input.End)
                throw new System.IO.InvalidDataException("The ideal pulse needs a distinct midpoint. Use source times closer to zero.");
            if (input.Time(input.Index(Sequence.Midpoint)) == Sequence.Midpoint) return input;
            var times = Enumerable.Range(0,input.Count).Select(input.Time).ToList();
            times.Insert(input.Index(Sequence.Midpoint)+1,Sequence.Midpoint);
            return new Track(times, times.Select(t => input.Sample(t, Sequence.Mode)));
        }

        static bool Transverse(V a, V b)
        {
            return a.X != 0 || a.Y != 0 || b.X != 0 || b.Y != 0;
        }

        bool Compatible(SpinRun prior)
        {
            var a = Sequence;
            var b = prior.Sequence;
            return a.Drive == b.Drive && a.Resonant == b.Resonant && a.CarrierHz == b.CarrierHz &&
                a.PhaseDegrees == b.PhaseDegrees && a.Accuracy == b.Accuracy && a.IdealPi == b.IdealPi &&
                (!a.IdealPi || a.Midpoint == b.Midpoint) && (!a.FrequencyDependent || LarmorHz == prior.LarmorHz);
        }

        int Substeps(double dt)
        {
            return Math.Max(1,(int)Math.Ceiling(modulation*dt*stepsPerCycle-1e-9));
        }

        void GaussPair(V left,V delta,double start,double dt,int k,int n,out V early,out V late)
        {
            double d = Math.Sqrt(3)/6;
            double x = (k + .5 - d)/n, y = (k + .5 + d)/n;
            V a = Sequence.Driven(left + x*delta, start + dt*x, LarmorHz, false);
            V b = Sequence.Driven(left + y*delta, start + dt*y, LarmorHz, false);
            V average = .5*(a+b), skew = (b-a)*(2*d);
            early = average-skew;
            late = average+skew;
        }

        void Prepare(int i,double start,double dt,V[] pair)
        {
            int n = Substeps(dt);
            V delta = (fields[i]-starts[i])*2;
            for (int k=0;k<n;k++)
                GaussPair(starts[i],delta,start,dt,k,n,out pair[2*k],out pair[2*k+1]);
        }

        // Apply the same step to signed spinors, every vector and fractional
        // playhead samples. The static resonant case retains the fast rotation.
        Propagator Evolve(Propagator u, int i, int member, double start, double dt, double fraction = 1, V[] prepared = null)
        {
            V mid = fields[i], left = starts[i], m = Members[member];
            double sign = Sequence.PositiveHamiltonian ? -1 : 1;
            V delta = (mid - left) * (2 * fraction);
            if (modulation == 0 || !Transverse(left, mid))
            {
                V b = Sequence.Driven(left + .5*delta, start, LarmorHz, false);
                return u.Advance(Field(b, m), sign*dt);
            }

            // Fourth-order commutator-free Magnus step. Evaluate the actual
            // quadratures at both Gauss nodes, even within one held sample.
            int n = Substeps(dt);
            double half = sign*dt/(2*n);
            for (int k = 0; k < n; ++k)
            {
                V early, late;
                if (prepared == null) GaussPair(left,delta,start,dt,k,n,out early,out late);
                else { early = prepared[2*k]; late = prepared[2*k+1]; }
                u = u.Advance(Field(early,m),half).Advance(Field(late,m),half);
            }
            return u;
        }
    }
}

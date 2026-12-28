using System;
using System.Linq;
using V = System.Windows.Media.Media3D.Vector3D;

namespace Bloch
{
    // U = w I + i v·σ. Accumulate signed half angles, retaining the sign
    // of a 2π rotation, which cannot be recovered from a vector trajectory.
    struct Propagator
    {
        public double W;
        public V Axis;
        public static Propagator Identity { get { return new Propagator { W = 1 }; } }

        public Propagator Advance(V b, double dt)
        {
            double magnitude = b.Length;
            if (magnitude == 0 || dt == 0) return this;
            double a = magnitude * dt * .5;
            double c = Math.Cos(a);
            V v = b * (Math.Sin(a) / magnitude);
            return new Propagator { W = c*W - V.DotProduct(v, Axis),
                Axis = c*Axis + W*v - V.CrossProduct(v, Axis) };
        }
        public V Apply(V v)
        {
            return (W*W - Axis.LengthSquared)*v + 2*V.DotProduct(Axis,v)*Axis + 2*W*V.CrossProduct(v,Axis);
        }
        public double Match(Propagator other)
        {
            return Math.Min(1, Math.Abs(W*other.W + V.DotProduct(Axis, other.Axis)));
        }
        static string Complex(double real, double imaginary)
        {
            Func<double,string> fmt = x => (Math.Abs(x)<.0005 ? 0 : x).ToString("0.000", Numbers.Invariant);
            return fmt(real) + (imaginary <= -.0005 ? " − " : " + ") + fmt(Math.Abs(imaginary)) + "i";
        }
        public string Matrix()
        {
            return "│ " + Complex(W,Axis.Z).PadLeft(15) + "   " + Complex(Axis.Y,Axis.X).PadLeft(15) + " │\n" +
                "│ " + Complex(-Axis.Y,Axis.X).PadLeft(15) + "   " + Complex(W,-Axis.Z).PadLeft(15) + " │";
        }
        public string Amplitudes(V unit)
        {
            double a = Math.Sqrt(Numbers.Clamp((1 + unit.Z)/2, 0, 1));
            double x = a > 1e-10 ? unit.X/(2*a) : 1;
            double y = a > 1e-10 ? unit.Y/(2*a) : 0;
            return "α   " + Complex(a*W+x*Axis.Y-y*Axis.X, a*Axis.Z+x*Axis.X+y*Axis.Y) +
                   "\nβ   " + Complex(-a*Axis.Y+x*W+y*Axis.Z, a*Axis.X+y*W-x*Axis.Z);
        }
    }

    sealed partial class SpinRun
    {
        public readonly int Inspected;
        public readonly double Peak;
        readonly object matrixLock = new object();
        int cachedSpin = -1;
        Propagator[] operations;

        public Propagator Unitary(double time, ReferenceFrame frame, int member = 0)
        {
            time = Numbers.Clamp(time, Mean.Start, Mean.End);
            int i = Mean.Index(time);
            double sign = Sequence.PositiveHamiltonian ? -1 : 1;
            Propagator u;
            lock (matrixLock)
            {
                if (member != cachedSpin)
                {
                    var states = new Propagator[Mean.Count];
                    states[0] = Propagator.Identity;
                    for (int j = 0; j < fields.Length; j++)
                    {
                        var next = Evolve(states[j],j,member,Mean.Time(j),Mean.Time(j+1)-Mean.Time(j));
                        states[j+1] = FlipsAt(j+1) ? next.Advance(new V(1,0,0),sign*Math.PI) : next;
                    }
                    operations = states;
                    cachedSpin = member;
                }
                u = operations[i];
            }
            if (i < fields.Length && time > Mean.Time(i))
                u = Evolve(u,i,member,Mean.Time(i),time-Mean.Time(i),
                    (time-Mean.Time(i))/(Mean.Time(i+1)-Mean.Time(i)));
            return frame.Moving ? u.Advance(new V(0,0,1),
                Quantity.Turn * Math.IEEERemainder(frame.Hz * time, 2)) : u;
        }

        public V Applied(double t, ReferenceFrame frame, int member)
        {
            V b = Sequence.Calibrate(Sequence.Input.Sample(t, Sequence.Mode));
            if (member >= 0) b = Field(b, Members[member]);
            return Sequence.Driven(b, t, Sequence.FrequencyDependent ? LarmorHz : frame.Hz, frame.Lab);
        }

        public V MemberAt(double time, int member, ReferenceFrame frame)
        {
            return frame.At(Spin(member, Mean.Index(time), time), time);
        }

        public string Compare(SpinRun pin, ReferenceFrame frame)
        {
            if (Members.Length != 1 || pin.Members.Length != 1) return "";
            var a = Unitary(Mean.End, frame);
            var b = pin.Unitary(pin.Mean.End, frame);
            string gate = "Gate  " + Percent(a.Match(b));
            V input = Sequence.StartVector;
            V baseline = pin.Sequence.StartVector;
            if (Sequence.Probe >= 0 && pin.Sequence.Probe >= 0) baseline = input;
            if (!Pure(input) || !Pure(baseline)) return gate;
            double match = (1 + V.DotProduct(a.Apply(input), b.Apply(baseline))) / 2;
            return "State  " + Percent(match) + "     " + gate;
        }

        public static bool Pure(V v) { return Math.Abs(v.Length - 1) < 1e-8; }
        public static string Percent(double value)
        {
            return (100*Numbers.Clamp(value,0,1)).ToString("0.00", Numbers.Invariant) + "%";
        }
    }
}

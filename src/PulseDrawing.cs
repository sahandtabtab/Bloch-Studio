using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using V = System.Windows.Media.Media3D.Vector3D;

namespace Bloch
{
    sealed partial class Projection
    {
        public bool Pick(Point point, out V direction)
        {
            Vector q = (point - Center) / radius;
            direction = q.X*right + q.Y*down + Math.Sqrt(Math.Max(0,1-q.LengthSquared))*V.CrossProduct(down,right);
            return q.LengthSquared <= 1;
        }

        // Trace the solver at the display time, including a fractional final step.
        // For very fast carriers sample a small window on either side of the
        // playhead. Never join widely separated turns with a straight chord.
        void PathPart(Layer l, SpinRun run, ReferenceFrame frame, double time, Func<double,V> value,
                      string color, bool pin, bool extra, bool rwa = false)
        {
            double a = run.Mean.Start, b = run.Mean.End;
            var past = new List<Point>();
            var future = new List<Point>();
            bool all = pin || l.Trail == Trail.Entire;
            bool dense = frame.Nearby(run);
            bool predict = l.Forecast && !all;
            double from = !pin && l.Trail == Trail.Recent ? Math.Max(a, time-.2*(b-a)) : a;
            var path = !pin && !extra && !frame.Moving ? l.TrailPath(frame,zoom) : run.Mean;
            double before = double.NegativeInfinity;
            Action flush = () => {
                art.Path(future,colors.Tone(color,rwa ? .54 : .34),2*l.Width,rwa);
                if (pin) art.Path(past,colors.Tone(color,.67),1.8,true);
                else art.Path(past,color,(rwa ? 2.25 : 2.65)*l.Width,rwa || l.Stroke == Stroke.Dashed);
                past.Clear();
                future.Clear();
            };
            Action<double> append = t => {
                if (run.Sequence.IdealPi && before<run.Sequence.Midpoint && t>=run.Sequence.Midpoint) flush();
                before = t;
                Point p = Project(value(t)*l.Scale);
                if ((all || t <= time) && (extra || dense || pin)) past.Add(p);
                if (t >= time && predict) future.Add(p);
            };
            if (dense)
            {
                double dt = 1 / (64*(Math.Abs(frame.Hz) + run.Peak/Quantity.Turn));
                for (int i = -96; i <= 96; ++i)
                {
                    double t = time + i*dt;
                    if (t >= from && t <= b) append(t);
                }
            }
            else
            {
                double start = extra || pin ? from : time;
                int index = path.Index(start);
                append(start);
                for (int i = index; i < path.Count-1; ++i)
                {
                    double t = path.Time(i), end = path.Time(i+1);
                    if (!all && !predict && t > time) break;
                    int steps = frame.Moving ? Math.Max(1,(int)Math.Ceiling(64*Math.Abs(frame.Hz)*(end-t))) : 1;
                    double previous = t;
                    for (int j = 1; j <= steps; j++)
                    {
                        double at = j == steps ? end : t + (end-t)*j/steps;
                        if (!all && previous < time && time < at && time > start) append(time);
                        if (at > start) append(at);
                        previous = at;
                    }
                }
            }
            flush();
            if (pin) art.Circle(Project(value(time)*l.Scale),5,null,color,1.6);
        }

        void PulseMarks(Layer l, ReferenceFrame frame, double time)
        {
            var r = l.Run;
            double t = l.Local(time);
            string color = colors.Colors[l.VectorColor];
            if (l.AxisGuide || l.FieldArrow)
            {
                V b = r.Applied(t,frame,l.Member);
                if (b.Length > 0)
                {
                    string tint = colors.Colors[l.Color == 4 ? 2 : 4];
                    V axis = b / b.Length;
                    if (l.AxisGuide) art.Line(Project(-1.11*axis),Project(1.11*axis),colors.Tone(tint,.86),1.9,true);
                    if (l.FieldArrow)
                    {
                        double peak = r.Peak + (frame.Lab ? Math.Abs(frame.Hz)*Quantity.Turn : 0);
                        Arrow(Project(.96*b/Math.Max(peak,b.Length)),tint,3.7,20);
                    }
                }
            }
            bool trace = l.Trail != Trail.None;
            if (trace && (frame.Nearby(r) || (l.Forecast && l.Trail != Trail.Entire && l.Stroke != Stroke.Points)))
                PathPart(l,r,frame,t,u => frame.At(r.Value(u),u),color,false,false);
            if (l.ComparingRwa)
            {
                var co = r.Rwa;
                string gold = colors.Polar;
                Func<double,V> reference = u => frame.At(co.Value(u),u);
                if (trace) PathPart(l,co,frame,t,reference,gold,false,true,true);
                Point p = Project(reference(t)*l.Scale);
                if (l.Arrow) art.Line(Center,p,gold,2*l.Width,true);
                if (l.Tip || l.Arrow) art.Circle(p,6*l.Width,null,gold,2);
                if (l.PinFinal || l.Forecast) art.Circle(Project(reference(co.Mean.End)*l.Scale),9,null,gold,1.7);
            }
            if (l.Pin != null)
            {
                var pin = l.Pin;
                double q = (t-r.Mean.Start)/r.Sequence.Duration;
                double at = pin.Mean.Start + q*pin.Sequence.Duration;
                PathPart(l,pin,frame,at,u => frame.At(pin.Value(u),u),colors.Muted,true,false);
                if (pin.Sequence.Probe == 0)
                    for (int k = 1; k <= 2; k++)
                    {
                        var direction = Sequence.Inputs[k];
                        PathPart(l,pin,frame,at,u => pin.Unitary(u,frame).Apply(direction), colors.Colors[k],true,false);
                    }
            }
            int count = r.Sequence.Probe == 0 ? 2 : l.Member >= 0 ? 1 : 0;
            for (int k = 1; k <= count; k++)
            {
                int j = k;
                string tint = colors.Colors[(l.Color+k)%6];
                Func<double,V> value = u => l.Member >= 0 ? r.MemberAt(u,l.Member,frame) :
                    r.Unitary(u,frame).Apply(Sequence.Inputs[j]);
                if (trace) PathPart(l,r,frame,t,value,tint,false,true);
                Point p = Project(value(t)*l.Scale);
                if (l.Arrow) Arrow(p,tint,3.5*l.Width,21*l.Width);
                if (l.Tip) art.Circle(p,4*l.Width,tint);
                if (l.PinFinal || l.Forecast) art.Circle(Project(value(r.Mean.End)*l.Scale),6,null,tint,1.7);
            }
        }
    }

    static class WavePicture
    {
        public const double Height = 166;
        public static void Impulse(Artwork a,double x,double top,double bottom,string color)
        {
            a.Line(new Point(x,top+2),new Point(x,bottom-2),color,1.6,true);
            a.Text(new Point(x+15,top+9),"πₓ",15,color);
        }
        public static Layer Source(Figure f)
        {
            return f.Active.Visible && f.Active.Run != null ? f.Active : f.Layers.FirstOrDefault(l => l.Visible && l.Run != null);
        }
        public static double Value(Sequence s, Sequence target, V raw, int k)
        {
            double v = WaveStroke.Get(raw,k);
            if (s == target) return v;
            if (target.Normalized && target.Gain(k)==0) return s.Normalized ? v : 0;
            if (s.Normalized) v *= s.Gain(k);
            return target.Normalized && target.Gain(k) != 0 ? v / target.Gain(k) : v;
        }
        public static double Range(Sequence s, SpinRun pin)
        {
            double range = s.Limit;
            if (pin != null)
            {
                var q = pin.Sequence;
                for (int k = 0; k < 3; ++k)
                for (int i = 0; i < q.Input.Count; ++i)
                    range = Math.Max(range,Math.Abs(Value(q,s,q.Input.At(i),k)));
            }
            return range;
        }

        public static void Curve(Artwork a, Palette p, Sequence source, Sequence units, int k,
            double left, double width, double center, double scale, bool pin, string color, double weight)
        {
            var data = source.Input;
            var line = new List<Point>();
            for (int i = 0; i < data.Count; i++)
            {
                double x = left + width*((data.Time(i)-data.Start)/source.Duration);
                if (i > 0 && source.Mode == Sampling.Hold) line.Add(new Point(x,line.Last().Y));
                line.Add(new Point(x,center - scale*Value(source,units,data.At(i),k)));
            }
            if (!pin)
            {
                var fill = new List<Point>(line);
                fill.Add(new Point(left+width,center));
                fill.Add(new Point(left,center));
                a.Path(fill,null,0,false,p.Tone(color,.115));
            }
            a.Path(line, pin ? p.Tone(color,.7) : color, weight,pin);
            if (k==0 && source.IdealPi)
                Impulse(a,left+.5*width,center-12,center+12,pin ? p.Muted : p.Polar);
        }

        public static void Draw(Figure f, Artwork a, Palette ink, bool corner, double top = 0, bool transparent = false, PlotLayout plots = null)
        {
            var layer = Source(f);
            if (layer == null) return;
            var s = layer.Run.Sequence;
            var rows = Enumerable.Range(0,3).Where(k => (s.Hidden & (1<<k))==0).ToArray();
            if (rows.Length == 0) return;
            double x = corner ? 29 : 60, w = corner ? 146 : 544;
            if (!corner && plots != null && layer.Start == f.Start && layer.End == f.End)
            {
                x=plots.X(f.Start);
                w=plots.X(f.End)-x;
            }
            double y = corner ? 526 : top+4, h = corner ? 78 : 128;
            double band = h / rows.Length, range = Range(s,layer.Pin);
            double t = layer.Local(f.Time);
            if (corner && !transparent)
                a.Path(new[] {new Point(5,y-5),new Point(181,y-5),new Point(181,632),new Point(5,632)},null,0,false,ink.Paper);
            for (int i = 0; i < rows.Length; i++)
            {
                int k = rows[i];
                string color = (s.Muted & (1<<k)) != 0 ? ink.Muted : ink.Colors[k];
                double center = y + (i+.5)*band;
                double label = x-(corner?16:31);
                a.Text(new Point(label,center),s.Normalized?"u":"b",corner?13:18,color,true);
                a.Text(new Point(label+(corner?6:8),center+4),"xyz"[k].ToString(),corner?10:13,color,true);
                a.Line(new Point(x,center),new Point(x+w,center),ink.Rule,1);
                if (layer.Pin != null)
                    Curve(a,ink,layer.Pin.Sequence,s,k,x,w,center,band*.42/range,true,color,1.2);
                Curve(a,ink,s,s,k,x,w,center,band*.42/range,false,color,corner?1.35:1.9);
            }
            double px = x+w*(t-s.Input.Start)/s.Duration;
            a.Line(new Point(px,y),new Point(px,y+h),ink.Ink,1.2);
            a.Text(new Point(x+w*.5,y+h+(corner?12:15)),Quantity.Format(t-s.Input.Start,"s",4)+"  /  "+
                Quantity.Format(s.Duration,"s",4),corner?11:15,ink.Muted);
        }
    }
}

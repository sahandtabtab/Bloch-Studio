using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using V = System.Windows.Media.Media3D.Vector3D;

namespace Bloch
{
    enum PenTool { Draw, Line, Pulse, Point, Erase, Scrub }

    // Edits live on a private copy until the entire mouse gesture is accepted.
    sealed class WaveStroke
    {
        readonly Track source;
        readonly int row;
        readonly PenTool tool;
        readonly int anchor;
        readonly double level, increment, limit;
        int last;
        double previous;
        readonly double[] times;
        readonly V[] values;

        public static double Get(V v, int axis) { return axis == 0 ? v.X : axis == 1 ? v.Y : v.Z; }
        public static void Put(ref V v, int axis, double value)
        {
            if (axis == 0) v.X = value;
            else if (axis == 1) v.Y = value;
            else v.Z = value;
        }

        public WaveStroke(Track data, int axis, PenTool tool, int index, double value, double step = 0, double range = 1)
        {
            source = data;
            row = axis;
            this.tool = tool;
            increment = step;
            limit = range;
            anchor = last = index;
            level = previous = value;
            times = Enumerable.Range(0, data.Count).Select(data.Time).ToArray();
            values = Enumerable.Range(0, data.Count).Select(data.At).ToArray();
            Move(index, value);
        }

        public void Move(int index, double value)
        {
            if (tool == PenTool.Point) index = anchor;
            if (tool == PenTool.Line || tool == PenTool.Pulse)
            {
                for (int i = Math.Min(anchor, last); i <= Math.Max(anchor, last); ++i) values[i] = source.At(i);
                last = anchor;
                previous = level;
            }
            int end = Math.Max(last, index);
            if (tool == PenTool.Pulse && last != index) end--;
            for (int i = Math.Min(last, index); i <= end; i++)
            {
                double u = index == last ? 1 : (times[i] - times[last]) / (times[index] - times[last]);
                double y = tool == PenTool.Erase ? 0 : tool == PenTool.Pulse ? level : previous + u * (value - previous);
                Put(ref values[i], row, increment > 0 ? PulseTools.Snap(y,increment,limit) : y);
            }
            last = index;
            previous = value;
        }

        public V At(int index) { return values[index]; }
        public Track Snapshot() { return new Track(times, values); }

        public static Track Process(Track data, int row, bool smooth)
        {
            var result = new V[data.Count];
            for (int i = 0; i < data.Count; i++)
            {
                V v = data.At(i);
                double y = 0;
                if (smooth)
                {
                    V a = data.At(Math.Max(0, i - 1)), b = data.At(Math.Min(data.Count - 1, i + 1));
                    y = Get((a + 2 * v + b) / 4, row);
                }
                Put(ref v, row, y);
                result[i] = v;
            }
            return new Track(Enumerable.Range(0, data.Count).Select(data.Time), result);
        }

        public static Track Resize(Sequence s, double duration, int count, bool uniform)
        {
            Numbers.Range(count, 2, Track.Limit, "Control samples");
            Numbers.Range(duration, 1e-15, 1e12, "Length");
            var times = new double[count];
            var values = new V[count];
            for (int i = 0; i < count; i++)
            {
                double u = uniform ? (double)i / (count - 1) : (s.Input.Time(i) - s.Input.Start) / s.Duration;
                times[i] = s.Input.Start + duration * u;
                values[i] = uniform ? s.Input.Sample(i == count - 1 ? s.Input.End : s.Input.Start + s.Duration * u, s.Mode)
                    : s.Input.At(i);
            }
            if (uniform && s.Mode == Sampling.Hold)
            {
                // Average over the overlap with each old interval. The last timestamp
                // remains a boundary value and contributes no area.
                var source = s.Input;
                int j = 0;
                for (int i = 0; i < count - 1; ++i)
                {
                    double a = source.Start + s.Duration * ((double)i / (count-1));
                    double b = i == count-2 ? source.End : source.Start + s.Duration * ((double)(i+1) / (count-1));
                    V integral = new V();
                    for (double t = a; t < b; )
                    {
                        while (j+1 < source.Count-1 && source.Time(j+1) <= t) j++;
                        double end = Math.Min(b, source.Time(j+1));
                        if (end <= t) throw new System.IO.InvalidDataException("Resampling lost time precision.");
                        integral += source.At(j) * (end-t);
                        t = end;
                    }
                    values[i] = integral / (b-a);
                }
            }
            return new Track(times, values);
        }
    }

    sealed class WaveView : PlaybackView
    {
        const double LeftEdge = 59;
        readonly DrawingCache cache = new DrawingCache();
        Figure figure;
        Sequence sequence;
        Palette ink;
        WaveStroke stroke;
        Size fitted;
        bool scrubbing;
        public PenTool Tool;
        public bool Snap;
        public double Step = .25;
        public bool Scrubbing { get { return scrubbing && IsMouseCaptured; } }
        public bool Locked { get; set; }
        double range, level;
        int index;
        public double Increment { get { return Snap ? Step : 0; } }
        public int Row { get; private set; }
        public Action<Track, double, bool> Changed;
        public Action<double> Seek;
        public Action<string> Status;
        public Action Cancel;
        public Func<bool> CanPreview;
        public Action<Exception> Invalid;
        bool waiting;
        public string Unit;
        public double UnitScale;
        public bool Drawing { get { return stroke != null; } }
        public double PointerTime { get; private set; }
        double Span { get { return Math.Max(1, ActualWidth - LeftEdge - 93); } }
        double Band { get { return Math.Max(1, (ActualHeight - 22) / 3); } }
        double Radius { get { return Band * .41; } }
        double X(double t) { return LeftEdge + Span * ((t - sequence.Input.Start) / sequence.Duration); }

        public WaveView()
        {
            Cursor = Cursors.Cross;
            Focusable = true;
            MouseDown += (sender, e) => {
                if (sequence == null || IsMouseCaptured) return;
                if (e.ChangedButton != MouseButton.Left && e.ChangedButton != MouseButton.Right) return;
                Focus();
                var p = e.GetPosition(this);
                scrubbing = Tool == PenTool.Scrub || e.ChangedButton == MouseButton.Right || p.Y > Band * 3;
                if (!scrubbing)
                {
                    Row = (int)Numbers.Clamp(p.Y / Band, 0, 2);
                    if (Locked || (sequence.Hidden & (1 << Row)) != 0 || p.X > LeftEdge + Span) return;
                }
                if (!scrubbing && p.X < LeftEdge) { Redraw(); return; }
                CaptureMouse();
                Update(p, false);
                e.Handled = true;
            };
            MouseMove += (sender, e) => { if (IsMouseCaptured) Update(e.GetPosition(this), false); };
            MouseUp += (sender, e) => {
                if (!IsMouseCaptured) return;
                Update(e.GetPosition(this), true);
                ReleaseMouseCapture();
            };
            LostMouseCapture += delegate { Abort(); };
        }

        public void Abort()
        {
            if (stroke != null)
            {
                stroke = null;
                waiting = false;
                Cancel();
                Redraw();
                DrawFrame();
            }
            if (IsMouseCaptured) ReleaseMouseCapture();
        }

        public void Set(Figure scene, double scale, string unit)
        {
            figure = scene;
            sequence = scene == null ? null : scene.Active.Run.Sequence;
            if (scene != null) ink = new Palette(scene);
            if (sequence != null)
            {
                range = Math.Max(WavePicture.Range(sequence,scene.Active.Pin),Increment);
                if ((sequence.Hidden & (1<<Row)) != 0)
                    Row = Enumerable.Range(0,3).FirstOrDefault(k => (sequence.Hidden & (1<<k)) == 0);
            }
            UnitScale = scale;
            Unit = unit;
            fitted = new Size();
            if (sequence != null) DrawFrame();
        }

        internal void Update(Point p, bool final)
        {
            var input = sequence.Input;
            double u = Numbers.Clamp((p.X - LeftEdge) / Span, 0, 1);
            PointerTime = input.Start + sequence.Duration * u;
            if (scrubbing) { Seek(figure.Active.Offset + PointerTime); return; }
            int i = input.Index(PointerTime);
            if (i < input.Count - 1 && input.Time(i + 1) - PointerTime < PointerTime - input.Time(i)) ++i;
            double y = Numbers.Clamp(((Row + .5) * Band - p.Y) / Radius, -1, 1);
            y = PulseTools.Snap(y*range,Increment,range);
            level = y;
            index = i;
            if (stroke == null) stroke = new WaveStroke(input, Row, Tool, i, y, Increment, range);
            else stroke.Move(i, y);
            Status("xyz"[Row] + "   " + sequence.Amplitude(WaveStroke.Get(stroke.At(i),Row)) +
                "   ·   " + Quantity.Format(input.Time(i) + figure.Active.Offset,"s"));
            Redraw();
            waiting = !final && !CanPreview();
            if (!waiting) Send(final);
        }

        public void FlushPending()
        {
            if (waiting && stroke != null) Send(false);
        }

        void Send(bool final)
        {
            waiting = false;
            Track data;
            try { data = stroke.Snapshot(); }
            catch (System.IO.InvalidDataException ex) { Abort(); Invalid(ex); return; }
            if (final) stroke = null;
            Changed(data, PointerTime, final);
        }

        void Redraw()
        {
            if (sequence == null || ActualHeight < 34 || ActualWidth < 100) return;
            fitted = RenderSize;
            var data = sequence.Input;
            var a = new Artwork(ActualWidth, ActualHeight);
            int divisions = Span < 450 ? 2 : 4;
            for (int j = 0; j <= divisions; j++)
            {
                double x = LeftEdge + Span * j / divisions;
                a.Line(new Point(x, 0), new Point(x, 3 * Band), ink.Rule, .7);
                a.Text(new Point(x - (j == divisions ? 6 : 0), Band * 3 + 10),
                    Numbers.Short((figure.Active.Start + sequence.Duration * j / divisions) / UnitScale) + " " + Unit, 13, ink.Muted);
            }
            for (int k = 0; k < 3; ++k)
            {
                double y0 = Band * (k + .5);
                string color = (sequence.Muted & (1 << k)) == 0 ? ink.Colors[k] : ink.Muted;
                if (k == Row)
                    a.Path(new[] { new Point(0, y0 - 11), new Point(35, y0 - 11),
                        new Point(35, y0 + 11), new Point(0, y0 + 11) }, null, 0, false, ink.Hover);
                a.Text(new Point(13, y0), sequence.Normalized ? "u" : "b", 18, color, true);
                a.Text(new Point(23, y0 + 4), "xyz"[k].ToString(), 14, color, true);
                a.Line(new Point(LeftEdge, y0), new Point(LeftEdge + Span, y0), ink.Tone(ink.Muted,.56), .9);
                if (Band >= 42 && sequence.Normalized)
                {
                    a.Text(new Point(30, y0 - Radius), range.ToString("G3", Numbers.Invariant), 11, ink.Muted);
                    a.Text(new Point(30, y0 + Radius), (-range).ToString("G3", Numbers.Invariant), 11, ink.Muted);
                }
                if (k > 0) a.Line(new Point(LeftEdge, k * Band), new Point(LeftEdge + Span, k * Band), ink.Rule, .75);
                if ((sequence.Hidden & (1<<k)) != 0)
                {
                    a.Text(new Point(LeftEdge+Span/2,y0-8),"Hidden",13,ink.Muted);
                    continue;
                }
                if (stroke != null && Snap && k==Row && Tool!=PenTool.Erase)
                {
                    double stride = Step*Math.Max(1,Math.Ceiling(range/Step/6));
                    for (int j = -6; j <= 6; j++)
                        if (Math.Abs(j*stride) <= range)
                        {
                            double yp = y0 - Radius*j*stride/range;
                            a.Line(new Point(LeftEdge,yp),new Point(LeftEdge+Span,yp),ink.Tone(color,.22),.8);
                        }
                    double at = y0 - Radius*level/range;
                    a.Line(new Point(LeftEdge,at),new Point(LeftEdge+Span,at),ink.Tone(color,.7),1.1);
                }
                var points = new List<Point>();
                for (int i = 0; i < data.Count; ++i)
                {
                    V v = stroke == null ? data.At(i) : stroke.At(i);
                    double y = y0 - Radius * WaveStroke.Get(v, k) / range;
                    var p = new Point(X(data.Time(i)), y);
                    if (i > 0 && sequence.Mode == Sampling.Hold) points.Add(new Point(p.X, points.Last().Y));
                    points.Add(p);
                    if (data.Count < 65 || (Tool == PenTool.Point && data.Count < Span / 4))
                        a.Circle(p, 2.5, color);
                }
                var area = new List<Point>(points);
                area.Add(new Point(LeftEdge+Span,y0));
                area.Add(new Point(LeftEdge,y0));
                a.Path(area,null,0,false,ink.Tone(color,.12));
                if (figure.Active.Pin != null)
                    WavePicture.Curve(a,ink,figure.Active.Pin.Sequence,sequence,k,LeftEdge,Span,y0,Radius/range,true,color,1.3);
                a.Path(points, color, 1.8);
                if (k==0 && sequence.IdealPi) WavePicture.Impulse(a,X(sequence.Midpoint),0,Band,ink.Polar);
            }
            using (var dc = Paper.RenderOpen()) a.Draw(dc, cache);
        }

        public override void DrawFrame()
        {
            if (sequence == null || ActualHeight < 34 || ActualWidth < 100) return;
            if (fitted != RenderSize) Redraw();
            double t = stroke == null ? figure.Active.Local(figure.Time) : PointerTime;
            double x = X(t);
            var a = new Artwork(ActualWidth, ActualHeight);
            a.Line(new Point(x, 1), new Point(x, Band * 3), ink.Ink, 1.2);
            a.Circle(new Point(x, 3), 3, ink.Ink);
            var b = stroke == null ? sequence.Input.Sample(t,sequence.Mode) : stroke.At(index);
            for (int i = 0; i < 3; i++)
            {
                if ((sequence.Hidden & (1<<i)) != 0) continue;
                string color = (sequence.Muted & (1<<i)) != 0 ? ink.Muted : ink.Colors[i];
                double value = WaveStroke.Get(b,i);
                a.Text(new Point(ActualWidth-44,Band*(i+.5)),sequence.Amplitude(value),12.5,color);
                if (stroke==null)
                    a.Circle(new Point(x,Band*(i+.5)-Radius*value/range),3.4,ink.Panel,color,1.7);
            }
            using (var dc = Foreground.RenderOpen()) a.Draw(dc, cache);
        }
    }
}

using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using V = System.Windows.Media.Media3D.Vector3D;

namespace Bloch
{
    // Small linked plots. Only the cursor needs repainting on a playback tick.
    sealed class PulsePlot : PlaybackView
    {
        readonly bool response;
        readonly DrawingCache cache = new DrawingCache();
        Figure f;
        SpinRun run;
        int metric, hover = -1;
        bool gain;
        Size size;
        Point[] points;
        public Action<double> Seek;
        public Action<string> Show;
        double Span { get { return ActualWidth-16; } }
        double H { get { return ActualHeight-27; } }
        double X(double u) { return 8+Span*u; }
        double Y(double v) { return 5+H*(1-v); }

        public PulsePlot(bool sweep)
        {
            response=sweep;
            Cursor=Cursors.Cross;
            MouseLeftButtonDown += (sender,e)=>{ CaptureMouse(); Move(e.GetPosition(this)); };
            MouseLeftButtonUp += delegate { ReleaseMouseCapture(); };
            MouseMove += (sender,e)=>{ if (IsMouseCaptured || response) Move(e.GetPosition(this)); };
        }

        public void Set(Figure figure,int component=0,bool useGain=false)
        {
            f=figure;
            run=f==null ? null : f.Active.Run;
            metric=component;
            gain=useGain || (run!=null && (run.Sequence.Sweep==Sweep.Grid || run.Sequence.Sweep==Sweep.Rabi));
            size=new Size();
            points=null;
            hover=-1;
            DrawFrame();
        }

        void Move(Point p)
        {
            if (run==null || Span<=0) return;
            if (!response) Seek(f.Active.Start+run.Sequence.Duration*Numbers.Clamp((p.X-8)/Span,0,1));
            else if (points!=null)
            {
                int i=0;
                for (int j=1; j<points.Length; ++j)
                    if ((p-points[j]).LengthSquared < (p-points[i]).LengthSquared) i=j;
                hover=i;
                Show(Description(run,i,f.Frame));
                DrawFrame();
            }
        }

        public static string Description(SpinRun run,int i,ReferenceFrame frame)
        {
            var p=run.Members[i];
            V v=frame.At(run.Final(i),run.Mean.End);
            return "#"+(i+1)+"   Gain "+Numbers.Short(p.X)+"   Δ "+Quantity.Hz(p.Y)+
                "\nM   "+string.Join("   ",new[] {v.X,v.Y,v.Z}.Select(x=>x.ToString("0.000",Numbers.Invariant)));
        }

        public override void DrawFrame()
        {
            if (run==null || Span<24 || H<12) return;
            if (size!=RenderSize)
            {
                size=RenderSize;
                var ink=new Palette(f);
                var a=new Artwork(ActualWidth,ActualHeight);
                if (response) ResponseGraph(a,ink);
                else TimeGraph(a,ink);
                using (var dc=Paper.RenderOpen()) a.Draw(dc,cache);
            }
            using (var dc=Foreground.RenderOpen())
            {
                var a=new Artwork(ActualWidth,ActualHeight);
                if (response)
                {
                    if (hover>=0) a.Circle(points[hover],5,null,new Palette(f).Ink,1.5);
                }
                else
                {
                    double x=X((f.Active.Local(f.Time)-run.Mean.Start)/run.Sequence.Duration);
                    a.Line(new Point(x,2),new Point(x,H+8),new Palette(f).Ink,1.1);
                }
                a.Draw(dc,cache);
            }
        }

        void TimeGraph(Artwork a,Palette ink)
        {
            if (f.Frame.Nearby(run))
            {
                a.Text(new Point(ActualWidth/2,ActualHeight/2),"Dense path · nearby turns only",13,ink.Muted);
                return;
            }
            double max=Math.Max(1,run.Sequence.StartVector.Length);
            a.Line(new Point(8,Y(.5)),new Point(X(1),Y(.5)),ink.Rule,1);
            int member=f.Active.Member;
            var data=member<0 ? f.Active.Path(f.Frame) : f.Frame.Path(run.MemberTrack(member),
                u=>run.Spin(member,run.Mean.Index(u),u));
            for (int k=0; k<3; ++k)
            {
                var line=new Point[data.Count];
                for (int j=0; j<line.Length; ++j)
                    line[j]=new Point(X((data.Time(j)-data.Start)/run.Sequence.Duration),
                        Y(.5+.49*WaveStroke.Get(data.At(j),k)/max));
                a.Path(line,ink.Colors[k],1.45);
            }
            a.Text(new Point(10,H+17),"0",12,ink.Muted);
            a.Text(new Point(ActualWidth/2,H+17),"±"+Numbers.Short(max),12,ink.Muted);
            a.Text(new Point(ActualWidth-35,H+17),Quantity.Format(run.Sequence.Duration,"s",4),12,ink.Muted);
        }

        void ResponseGraph(Artwork a,Palette ink)
        {
            var members=run.Members;
            bool map=run.Sequence.Sweep==Sweep.Grid;
            bool scatter=run.Sequence.Sweep==Sweep.Custom || run.Sequence.Sweep==Sweep.Paired;
            double peak=Math.Max(run.Sequence.Initial.Length,1e-15);
            Func<V,double> axis=v=>gain ? v.X : v.Y;
            double low=members.Min(axis), high=members.Max(axis);
            int n=run.Sequence.Count;
            points=new Point[members.Length];
            if (!map) a.Line(new Point(8,Y(.5)),new Point(X(1),Y(.5)),ink.Rule,1);
            for (int j=0;j<members.Length;j++)
            {
                V v=f.Frame.At(run.Final(j),run.Mean.End);
                double value=metric==0 ? v.Z : metric==1 ? v.X : metric==2 ? v.Y : Math.Sqrt(v.X*v.X+v.Y*v.Y);
                double scale=metric==3 ? value/peak : .5+.5*value/peak;
                double x=high==low ? .5 : (axis(members[j])-low)/(high-low);
                if (map)
                {
                    double w=Span/n, h=H/n;
                    Point p=points[j]=new Point(X((j%n+.5)/n),Y((j/n+.5)/n));
                    a.Path(new[] {p+new Vector(-w/2,-h/2),p+new Vector(w/2,-h/2),
                        p+new Vector(w/2,h/2),p+new Vector(-w/2,h/2)},null,0,false,ink.Ramp(scale));
                }
                else
                {
                    points[j]=new Point(X(x),Y(scale));
                    if (scatter || members.Length<80) a.Circle(points[j],2.25,ink.Accent);
                }
            }
            if (!map && !scatter) a.Path(points,ink.Accent,1.6);
            a.Text(new Point(ActualWidth/2,H+17),map ? "Gain →     Offset ↑" :
                (gain ? "Gain   "+Numbers.Short(low)+" … "+Numbers.Short(high) :
                "Offset   "+Quantity.Hz(low)+" … "+Quantity.Hz(high)),13,ink.Muted);
        }
    }

    sealed partial class SpinRun
    {
        public Track MemberTrack(int member)
        {
            var values = paths[member];
            if (stride > 1)
            {
                values = new V[Mean.Count];
                values[0] = Sequence.StartVector;
                for (int i=1; i<Mean.Count; ++i) values[i] = Next(values[i-1],member,i-1);
            }
            return new Track(Enumerable.Range(0,Mean.Count).Select(Mean.Time),values);
        }
    }

    sealed partial class Editor
    {
        readonly PulsePlot historyPlot=new PulsePlot(false), responsePlot=new PulsePlot(true);
        readonly TextBlock[] fieldValues = new TextBlock[3], stateValues = new TextBlock[3];
        int responseMetric;
        bool useGain;

        void AttachAnalysis()
        {
            Find<Grid>("History").Children.Add(historyPlot);
            historyPlot.Seek=Seek;
            Find<Grid>("SweepPlot").Children.Add(responsePlot);
            responsePlot.Show=s=>Text("SweepReadout").Text=s;
            for (int i=0; i<3; i++)
            {
                Find<Panel>("Fields").Children.Add(fieldValues[i]=new TextBlock {FontSize=13,TextWrapping=TextWrapping.Wrap});
                Find<Panel>("Magnetization").Children.Add(stateValues[i]=new TextBlock {FontSize=14});
            }
            Click("Metric",()=>{
                bool either=Current.Sweep==Sweep.Paired || Current.Sweep==Sweep.Custom;
                var names=either ? new[] {"Offset","Gain"}.SelectMany(x=>Response.Labels.Select(y=>x+" · "+y)).ToArray() : Response.Labels;
                Ui.Options(Button("Metric"),names,responseMetric+(either && useGain ? 4 : 0),i=>{
                    responseMetric=i%4;
                    useGain=i>=4;
                    SetAnalysis(Scene);
                });
            });
        }

        void SetAnalysis(Figure figure)
        {
            if (!analysis || !Editing) return;
            var run=figure.Active.Run;
            bool ensemble=run.Members.Length>1;
            bool old=run.Sequence.PositiveHamiltonian;
            Text("Equations").Text="H/ℏ = "+(old ? "+" : "−")+"b · σ / 2       dM/dt = "+(old ? "b × M" : "M × b");
            Text("FieldLabel").Text=(figure.Frame.Lab ? "Lab field" : "Rotating field")+" · "+DriveNames[(int)run.Sequence.Drive]+
                (ensemble && figure.Active.Member<0 ? " · nominal" : "");
            for (int k=0;k<3;k++)
                fieldValues[k].Foreground=stateValues[k].Foreground=Palette.Brush(palette.Colors[k]);
            historyPlot.Set(figure);
            bool sweep=ensemble && !run.Preview;
            Find<StackPanel>("SweepPane").Visibility=Shown(sweep);
            if (sweep)
            {
                Ui.SelectText(Button("Metric"),Response.Labels[responseMetric]);
                responsePlot.Set(figure,responseMetric,useGain);
                Text("SweepReadout").Text=PulsePlot.Description(run,Math.Max(0,figure.Active.Member),figure.Frame);
            }
        }

        void PulseReadout(Figure f)
        {
            var layer=f.Active;
            var r=layer.Run;
            if (r==null) return;
            if (r.Preview)
            {
                var vector=f.Frame.Value(layer,f.Time);
                double[] valuesAtPointer={vector.X,vector.Y,vector.Z,vector.Length};
                for (int k=0;k<4;k++) values[k].Text=Numbers.Short(valuesAtPointer[k]);
                Text("Index").Text="Preview · "+Quantity.Format(layer.Local(f.Time),"s");
            }
            double t=layer.Local(f.Time);
            var s=r.Sequence;
            int i=s.Input.Index(t), j=layer.Member;
            Text("SampleIndex").Text="Sample "+(i+1)+" / "+s.Input.Count;
            if (!analysis) return;
            bool ensemble=r.Members.Length>1;
            var b=r.Applied(t,f.Frame,j);
            var v=j<0 ? f.Frame.Value(layer,f.Time) : r.MemberAt(t,j,f.Frame);
            Text("StateLabel").Text=j>=0 ? "Magnetization · member "+(layer.Inspect+1) :
                ensemble ? "Mean magnetization" : "Magnetization";
            for (int k=0;k<3;k++)
            {
                fieldValues[k].Text="xyz"[k]+" "+Quantity.Format(WaveStroke.Get(b,k)/Quantity.Turn,"Hz",4);
                stateValues[k].Text="xyz"[k]+" "+WaveStroke.Get(v,k).ToString("0.000",Numbers.Invariant);
            }
            var m=f.Frame.Value(layer,f.Time);
            Text("EnsembleData").Visibility=Shown(ensemble);
            Text("EnsembleData").Text=ensemble ? "Mean length  "+Numbers.Short(m.Length)+"   Transverse  "+
                Numbers.Short(Math.Sqrt(m.X*m.X+m.Y*m.Y))+(j<0 ? "" : "\nGain "+Numbers.Short(r.Members[j].X)+
                "    Offset "+Quantity.Hz(r.Members[j].Y)) : "";
            bool pure=SpinRun.Pure(s.StartVector) && (!ensemble || j>=0);
            bool physical=s.StartVector.Length<=1+1e-8;
            Text("RwaReadout").Visibility=Shown(r.Rwa!=null);
            if (r.Rwa!=null)
            {
                double error = r.RwaAngle(t);
                Text("RwaReadout").Text=(ensemble ? "Mean vs RWA   " : "Angle to RWA   ")+
                    (double.IsNaN(error) ? "undefined" : Numbers.Short(error)+"°");
            }
            Text("Probabilities").Visibility=Shown(physical);
            if (physical) Text("Probabilities").Text="P(0)   "+SpinRun.Percent((1+v.Z)/2)+"       P(1)   "+SpinRun.Percent((1-v.Z)/2);
            Text("Amplitudes").Visibility=Shown(pure);
            Text("Unitary").Visibility=Shown(!ensemble || j>=0);
            if (!ensemble || j>=0)
            {
                var u=r.Unitary(t,f.Frame,Math.Max(0,j));
                if (pure) Text("Amplitudes").Text=u.Amplitudes(s.StartVector);
                Text("Unitary").Text="U(t)\n"+u.Matrix();
            }
        }
    }
}

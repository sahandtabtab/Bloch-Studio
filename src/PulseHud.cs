using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using V = System.Windows.Media.Media3D.Vector3D;

namespace Bloch
{
    sealed partial class Editor
    {
        bool analysis, advanced, picking;
        double lastPass, phiAtPole;
        Figure completed, draftBeforeReplay;
        readonly double[] intervals = { .25, 0, 0 };
        readonly Button[] pens = new Button[6];

        static int UnitIndex(Sequence s) { return s.Normalized ? 0 : s.Hertz ? 2 : 1; }
        static int TimeUnit(double t) { return t >= 1 ? 0 : t >= .001 ? 1 : t >= 1e-6 ? 2 : 3; }

        void Replay()
        {
            if (completed == null || computing) return;
            Stop();
            if (draftBeforeReplay == null)
            {
                draftBeforeReplay = Scene;
                Scene = completed.Copy();
                Scene.WavePlacement=0;
                Scene.Seek(Scene.Start);
                picking = false;
            }
            else
            {
                Scene = draftBeforeReplay;
                draftBeforeReplay = null;
            }
            unit = TimeUnit(Current.Duration);
            Refresh();
            if (draftBeforeReplay != null) Play();
        }

        void PulseLayout()
        {
            bool small = Root.ActualWidth < 1120;
            Find<Border>("Left").Width = small ? 208 : 232;
            Find<Border>("Right").Width = Editing ? (small ? 257 : Root.ActualWidth >= 1300 ? 322 : 285) : small ? 232 : 254;
            double width = Root.ActualWidth - Find<Border>("Left").Width - Find<Border>("Right").Width;
            Text("Unitary").FontSize=small ? 10 : Root.ActualWidth < 1300 ? 11 : 12;
            bool compact = width < 690;
            bool tight = width < 570;
            bool direct = width >= 786;
            Button("SingleMode").Content = small ? "Single" : "Single spin";
            Find<StackPanel>("Pens").Visibility = Shown(direct);
            Button("WaveTool").Visibility = Shown(!direct);
            Button("PinWave").Content = Editing && Scene.Active.Pin != null ? "Unpin" : compact ? "Pin" : "Pin waveform";
            Find<CheckBox>("FieldArrow").Content = compact ? "Field" : "Field vector";
            Find<CheckBox>("AxisGuide").Content = compact ? "Axis" : "Rotation axis";
            foreach (string id in new[] {"Prev","Next"}) Button(id).Visibility = Shown(!Editing || !tight);
            Text("DurationLabel").Visibility = Shown(!Editing || !tight);
            Text("WaveUnits").Visibility = Shown(!tight);
            Text("WaveStatus").MaxWidth = Math.Max(88,width-366);
            Text("Time").MaxWidth = Editing ? (tight ? 108 : 135) : 220;
        }

        void ActiveButton(Button b, bool active)
        {
            b.Background = Palette.Brush(active ? palette.Hover : palette.Panel);
            b.Foreground = Palette.Brush(active ? palette.Accent : palette.Muted);
            b.BorderBrush = Palette.Brush(active ? palette.Accent : palette.Panel);
        }

        void AttachPulseTools()
        {
            AttachAnalysis();
            Click("Guide", PulseGuide);
            Click("Library", Library);
            Click("Replay",Replay);
            Click("FocusPlay",Play);
            Click("FocusExit",Present);
            Click("FocusExport",ExportFigure);
            Click("Analyze", () => { analysis = !analysis; Refresh(); });
            Click("Advanced", () => { advanced = !advanced; Refresh(); });
            Click("Samples", SampleEditor);
            Click("SnapStep", SnapPicker);
            Toggle("FieldArrow",(f,on) => f.Active.FieldArrow=on);
            Toggle("AxisGuide",(f,on) => f.Active.AxisGuide=on);
            Toggle("Forecast",(f,on) => f.Active.Forecast=on);
            Click("PinWave", () => Edit(f => f.Active.Pin = f.Active.Pin==null ? f.Active.Run : null));
            Click("SingleMode", () => Modify(s => { s.Probe=-1; s.Sweep=Sweep.Single; }));
            Click("EnsembleMode", () => { if (Current.Sweep == Sweep.Single) ChooseEnsemble(true); else ChooseEnsemble(); });
            Click("ProbeMode", () => Modify(s => { s.Probe=0; s.Sweep=Sweep.Single; }));
            Menu("Shapes",Sequence.Shapes,()=>-1,i=>Modify(s=>{s.IdealPi=false; s.ApplyShape(i);}));
            Click("Pick", () => { picking=!picking; Refresh(); });
            sphere.Pick = v => {
                if (!Editing || !picking || computing) return false;
                picking=false;
                Try(() => Modify(s => s.Initial = Direction(v,s.Initial.Length)));
                return true;
            };
            Find<CheckBox>("LinkY").Click += delegate { Try(()=>Modify(s => {
                s.Recalibrate(q=>{
                    if (!q.SeparateY) q.Y=q.XY;
                    q.SeparateY=!q.SeparateY;
                });
            })); };
            Toggle("Inspect",(f,on) => f.Active.Inspect = on ? 0 : -1);
            Field("MemberIndex",(f,v) => {
                int member = int.Parse(v,Numbers.Invariant);
                Numbers.Range(member,1,f.Active.Run.Members.Length,"Member");
                f.Active.Inspect=member-1;
            });
            ControlField("InitTheta",(s,x) => SetAngles(s,Numbers.Range(x,0,180,"θ"),Azimuth(s)));
            ControlField("InitPhi",(s,x) => {
                phiAtPole = x;
                SetAngles(s,Theta(s),x);
            });
            for (int i=0; i<4; i++)
            {
                int j=i;
                Click("State"+i,()=>Modify(s=>s.Initial=j==1 ? -Sequence.Inputs[0] : Sequence.Inputs[j==0 ? 0 : j-1]));
                Click("Probe"+i,()=>Modify(s=>s.Probe = s.Probe==j ? 0 : j));
            }
            for (int i=0; i<3; i++)
            {
                int mask = 1<<i;
                Find<CheckBox>("Show"+i).Click += delegate { Try(()=>Modify(s=>s.Hidden ^= mask)); };
                Find<CheckBox>("Drive"+i).Click += delegate { Try(()=>Modify(s=>s.Muted ^= mask)); };
            }
            for (int i=0; i<ToolNames.Length; i++)
            {
                var tool=(PenTool)i;
                var b=pens[i]=new Button { Content=ToolNames[i], FontSize=14, Padding=new Thickness(6,4,6,4) };
                b.Click += delegate { waves.Tool=tool; Refresh(); };
                Find<StackPanel>("Pens").Children.Add(b);
            }
        }

        static V Direction(V v, double magnitude) { return v * (magnitude>0 ? magnitude : 1); }
        static double Theta(Sequence s)
        {
            return s.Initial.Length==0 ? 0 : new PolarAngles(s.Initial).Theta*180/Math.PI;
        }
        double Azimuth(Sequence s)
        {
            var phi = new PolarAngles(s.Initial).Phi;
            return double.IsNaN(phi) ? phiAtPole : phi*180/Math.PI;
        }
        void SetAngles(Sequence s, double theta, double phi)
        {
            phiAtPole=phi%360;
            double a=theta*Math.PI/180, b=phiAtPole*Math.PI/180;
            double r=theta==180 ? 0 : Math.Sin(a);
            s.Initial=Direction(new V(r*Math.Cos(b),r*Math.Sin(b),Math.Cos(a)),s.Initial.Length);
        }

        void RefreshPulseTools()
        {
            bool live = draftBeforeReplay == null;
            PulseLayout();
            foreach (string id in new[] {"Left","SimulationPane","Simulate","Open","Save","Theme","Plots","Loop","Camera","Duration"})
                Find<FrameworkElement>(id).IsEnabled = live;
            Button("Replay").Visibility = Shown(Editing);
            Button("Replay").IsEnabled = completed != null && !computing;
            Button("Replay").Content = live ? "Replay" : "Back to draft";
            waves.Locked=!live;
            foreach (string id in new[] {"WaveTool","Pens","PinWave","Snap","SnapStep","FieldArrow","AxisGuide"})
                Find<FrameworkElement>(id).IsEnabled=live;
            if (!Editing) { picking=false; sphere.Cursor=Cursors.Hand; return; }
            Layer layer=Scene.Active;
            var s=Current;
            bool probes=s.Probe>=0;
            if (analysis || probes || !live) picking=false;
            Find<WrapPanel>("Legend").IsEnabled=live;
            Find<StackPanel>("ProbeChoices").Visibility=Shown(probes);
            Find<StackPanel>("InitialPane").Visibility=Find<StackPanel>("CartesianPane").Visibility=Shown(!probes);
            Find<StackPanel>("AdvancedPane").Visibility=Shown(advanced);
            Find<StackPanel>("EditPane").Visibility=Shown(!analysis);
            Find<StackPanel>("AnalysisPane").Visibility=Shown(analysis);
            Button("Analyze").Content=analysis ? "Edit fields" : "Analysis";
            Button("Advanced").Content=advanced ? "Less" : "More settings";
            Button("Pick").Content=picking ? "Cancel pick" : "Pick on sphere";
            sphere.Cursor=picking ? Cursors.Cross : Cursors.Hand;
            Ui.SelectText(Button("Shapes"),"Shapes");
            ActiveButton(Button("ProbeMode"),probes);
            ActiveButton(Button("SingleMode"),!probes && s.Sweep==Sweep.Single);
            ActiveButton(Button("EnsembleMode"),s.Sweep!=Sweep.Single);
            for (int i=0; i<4; ++i)
            {
                var b=Button("Probe"+i);
                ActiveButton(b,s.Probe==i);
                if (i>0) b.Foreground=Palette.Brush(palette.Colors[(layer.Color+i-1)%6]);
            }
            for (int i=0; i<3; ++i)
            {
                Find<CheckBox>("Show"+i).IsChecked=(s.Hidden & (1<<i))==0;
                Find<CheckBox>("Drive"+i).IsChecked=(s.Muted & (1<<i))==0;
            }
            for (int i=0; i<pens.Length; ++i) ActiveButton(pens[i],i==(int)waves.Tool);
            Find<CheckBox>("Inspect").IsChecked=layer.Inspect>=0;
            Find<TextBox>("MemberIndex").Visibility=Shown(layer.Inspect>=0);
            Find<TextBox>("MemberIndex").Text=(layer.Inspect+1).ToString();
            Find<TextBox>("InitTheta").Text=Numbers.Short(Theta(s));
            Find<TextBox>("InitPhi").Text=Numbers.Short(Azimuth(s));
            Find<CheckBox>("FieldArrow").IsChecked=layer.FieldArrow;
            Find<CheckBox>("AxisGuide").IsChecked=layer.AxisGuide;
            Find<CheckBox>("Forecast").IsChecked=layer.Forecast;
            Button("SnapStep").Visibility=Shown(waves.Snap);
            waves.Step=intervals[UnitIndex(s)];
            if (waves.Step==0) waves.Step=.25*Math.Pow(10,Math.Floor(Math.Log10(s.Display(s.Limit))))*(s.Hertz ? Quantity.Turn : 1);
            Button("SnapStep").Content=s.Amplitude(waves.Step);
            double range=Math.Max(WavePicture.Range(s,layer.Pin),waves.Increment);
            Text("WaveUnits").Text="Envelope   ·   ±"+s.Amplitude(range)+(s.Normalized ? " normalized" : "");
            Text("WaveStatus").Text=picking ? "Pick the initial spin on the sphere" : live ? "" : "Replay";
            Text("Match").Text=layer.Pin==null ? "" : "Pinned  ·  "+Quantity.Format(layer.Pin.Sequence.Duration,"s")+
                "\n"+layer.Run.Compare(layer.Pin,Scene.Frame);
        }

        bool WaveKey(Key key)
        {
            if (draftBeforeReplay!=null || Keyboard.Modifiers==ModifierKeys.Control) return false;
            var s=Current;
            var t=s.Input;
            int index=t.Index(Scene.Active.Local(Scene.Time)), k=waves.Row;
            if (key==Key.Left) index=Math.Max(0,index-1);
            else if (key==Key.Right) index=Math.Min(t.Count-1,index+1);
            else if (key==Key.Home) index=0;
            else if (key==Key.End) index=t.Count-1;
            else if (key==Key.Up || key==Key.Down || key==Key.Delete)
            {
                if ((s.Hidden & (1<<k))!=0) return true;
                int direction=key==Key.Up ? 1 : -1;
                V v=t.At(index);
                double x=WaveStroke.Get(v,k), range=Math.Max(s.Limit,waves.Increment);
                double value=waves.Snap ? PulseTools.Snap(x,waves.Step,range,direction) :
                    Numbers.Clamp(x+direction*range/(Keyboard.Modifiers==ModifierKeys.Shift ? 10 : 100),-range,range);
                WaveStroke.Put(ref v,k,key==Key.Delete ? 0 : value);
                Try(()=>Modify(q=>q.Input=PulseTools.Set(t,index,v)));
                return true;
            }
            else return false;
            Seek(t.Time(index)+Scene.Active.Offset);
            return true;
        }
    }
}

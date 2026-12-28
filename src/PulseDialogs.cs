using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using V = System.Windows.Media.Media3D.Vector3D;

namespace Bloch
{
    sealed partial class Editor
    {
        void SnapPicker()
        {
            var s=Current;
            double scale = s.Normalized ? 1 : Math.Pow(10,Math.Floor(Math.Log10(s.Display(s.Limit))))*
                (s.Hertz ? Quantity.Turn : 1);
            var levels = new[] { .1*scale,.25*scale,.5*scale };
            var labels=levels.Select(s.Amplitude).Concat(new[] {"Custom…"}).ToArray();
            Ui.Options(Button("SnapStep"),labels,Array.IndexOf(levels,waves.Step),index=>Try(()=>{
                int mode=UnitIndex(s);
                if (index<3) intervals[mode]=levels[index];
                else
                {
                    var form=new Form(window,Root,"Amplitude step","Set");
                    form.Note("Guides follow the chosen interval. Existing samples stay unchanged.");
                    string previous=s.Amplitude(waves.Step);
                    var box=form.Row("Step",new TextBox { Text=previous });
                    double value=0;
                    if (!form.Accept(()=>{
                        value=s.Normalized ? Numbers.Read(box.Text,"Step") : Quantity.Angular(box.Text,previous);
                        Numbers.Range(value,1e-15,1e12,"Step");
                    })) return;
                    intervals[mode]=value;
                }
                Refresh();
            }));
        }

        void SampleEditor()
        {
            var s=Current.Copy();
            var data=s.Input;
            var form=new Form(window,Root,"Samples and transforms","Apply",472);
            int i=data.Index(Scene.Active.Local(Scene.Time)), channel=waves.Row, operation=0;
            form.Note("Edit one sample or transform the waveform. Each Apply is one undo step.");
            var number=form.Row("Sample (1–"+data.Count+")",new TextBox { Text=(i+1).ToString() });
            var when=new TextBlock { Margin=new Thickness(0,2,0,7) };
            form.Add(when);
            var boxes=Enumerable.Range(0,3).Select(k=>form.Row("xyz"[k]+(s.Normalized ? " · normalized" :
                s.Hertz ? " · Hz" : " · rad/s"),new TextBox())).ToArray();
            Action show=()=>{
                when.Text="t = "+Quantity.Format(data.Time(i),"s")+(i+1<data.Count ?
                    "     Δt = "+Quantity.Format(data.Time(i+1)-data.Time(i),"s") : "     End boundary");
                for (int k=0; k<3; ++k) boxes[k].Text=Numbers.Exact(s.Display(WaveStroke.Get(data.At(i),k)));
            };
            show();
            number.TextChanged += delegate {
                int n;
                if (int.TryParse(number.Text,out n) && n>0 && n<=data.Count) { i=n-1; show(); }
            };
            form.Choice("Operation", new[] {"Edit sample","Scale","Reverse time","Invert sign","Smooth","Clear"},
                0, n=> { operation=n; foreach (var box in boxes) box.IsEnabled=n==0; });
            form.Choice("Transform",new[] {"X channel","Y channel","Z channel","All three"},channel,n=>channel=n);
            var factor=form.Row("Scale factor",new TextBox {Text="0.5"});
            if (!form.Accept(()=>{
                if (operation==0)
                {
                    Numbers.Range(int.Parse(number.Text),1,data.Count,"Sample");
                    V v=data.At(i);
                    for (int k=0; k<3; ++k)
                    {
                        string text=boxes[k].Text.Trim();
                        if (text==Numbers.Exact(s.Display(WaveStroke.Get(v,k)))) continue;
                        double x=s.Normalized ? Numbers.Read(text,"Sample") : Quantity.Angular(text,s.Hertz ? "1 Hz" : "");
                        WaveStroke.Put(ref v,k,x);
                    }
                    s.Input=PulseTools.Set(data,i,v);
                }
                else s.Input=PulseTools.Change(s,(PulseEdit)(operation-1),channel==3 ? -1 : channel,
                    operation==1 ? Numbers.Read(factor.Text,"Scale factor") : 1);
                s.ExpandRange();
            })) return;
            Submit(s,false,operation==0 ? (double?)data.Time(i) : null);
        }

        void PulseGuide()
        {
            var form=new Form(window,Root,"Pulse guide","Done",550,true);
            form.Note("Draw along a row to change a rotating-frame field. Right-drag to seek. Click a row and use ← → to choose a sample, ↑ ↓ to adjust it or Delete to zero it. Esc cancels a stroke. Use Snap to set repeatable heights.");
            form.Note("The solid trail follows the spin. The pale continuation ends at the predicted ring. Pin waveform keeps a dashed reference at the same fraction of pulse duration, even if the physical lengths differ. Replay recalls the last completed pass. F toggles focus.");
            var equation=new TextBlock {FontFamily=new System.Windows.Media.FontFamily("Cambria Math"),
                Margin=new Thickness(0,3,0,7)};
            equation.Inlines.Add("b(t) = (");
            foreach (char axis in "xyz")
            {
                if (axis!='x') equation.Inlines.Add(", ");
                equation.Inlines.Add("b");
                equation.Inlines.Add(new System.Windows.Documents.Run(axis.ToString()){
                    BaselineAlignment=BaselineAlignment.Subscript, FontSize=12});
                equation.Inlines.Add("(t)");
            }
            equation.Inlines.Add(")");
            form.Add(equation);
            form.Note("H/ℏ = −b·σ/2,     dM/dt = M × b\nA positive X drive carries +Z toward +Y. Legacy projects can reverse this sign. A normalized height of 1 with Ωx/(2π) = 10 kHz inverts a resonant spin in 50 µs. Try the inversion presets.");
            form.Note("Length is physical time. Duration beside playback is viewing time. Type 2 ms, 50 us or 1 MHz. A bare number uses the displayed unit. Clear Show to hide a trace. Clear Drive to mute a control without erasing it. Static detuning still acts.");
            form.Note("Lab shows circular polarization. Mlab = Rz(−ω₀t) Mrot. For the default sign the lab field includes +ω₀ along Z. Enter ω₀/(2π) in Hz. High frequencies show only nearby turns. Slow playback to resolve them.");
            form.Note("Pick a direction on the visible hemisphere. Angles preserve nonzero length. Each probe tests the same pulse on a different input. State match is squared overlap of pure final states. Gate match is |Tr(V†U)|/2. Analysis gives U(t), z probabilities and pure-state amplitudes.");
            form.Note("Ensemble gain multiplies X and Y, optionally Z. The offset is fixed per spin. Select Inspect member to follow one spin, or hover over the response plot to read its final values. The library stores only simulation layers beside the executable.");
            form.Accept(()=>{});
        }
    }
}

using System;
using System.IO;
using System.Linq;
using V = System.Windows.Media.Media3D.Vector3D;

namespace Bloch
{
    static partial class Tests
    {
        static V Area(Track t)
        {
            V sum = new V();
            for (int i = 1; i < t.Count; i++) sum += t.At(i-1)*(t.Time(i)-t.Time(i-1));
            return sum;
        }

        static void PulseChecks()
        {
            Near(Quantity.Angular("10 kHz","0"), 20000*Math.PI, "kHz");
            Near(Quantity.Angular("2","3 MHz") / Quantity.Turn, 2e6,"implicit prefix");
            Near(Quantity.Read("50 us","s"), 5e-5,"us alias");
            Near(Quantity.Read("1.5 ms","s"), .0015, "duration");
            Invalid(() => Quantity.Read("10 ms","Hz"));
            Near(PulseTools.Snap(-.125,.25,1),-.25,"symmetric snapping");
            Near(PulseTools.Snap(.26,.25,1,-1),.25,"next lower step");
            var s = Sequence.Inversion(false);
            Near(s.Duration,5e-5,"50 microseconds");
            Near(new SpinRun(s).Final(0).Z,-1,"10 kHz inversion");
            s.ConvertUnits(false);
            s.Recalibrate(cal=>cal.XY*=.5);
            Near(s.Input.At(0).X,Quantity.Turn*5000,"rescale in physical mode");
            s.ConvertUnits(true);
            Near(s.Input.At(0).X,1,"calibration and conversion consistent");
            s = Sequence.Inversion(true);
            Near(s.Calibrate(Area(s.Input)).X,Math.PI,"raised cosine area");
            var lab = new ReferenceFrame(true,1e7);
            Near(lab.At(new SpinRun(s).Value(s.Duration/2),s.Duration/2).Y,-1,"15 turns midway");
            var t = Read("0,0,0,0\n.012,40,5,0\n.023,0,0,1\n1,1,1,1");
            s.Input = t;
            Near((Area(WaveStroke.Resize(s,1,4,true))-Area(t)).Length,0,"short pulse retained");
            Near((Area(PulseTools.Change(s,PulseEdit.Reverse,-1,1))-Area(t)).Length,0,"reverse irregular hold");
            var rev = PulseTools.Change(s,PulseEdit.Reverse,0,1);
            Near(rev.Sample(.98,Sampling.Hold).X,40,"reverse one row");
            Near(rev.Sample(.02,Sampling.Hold).Y,5,"other rows unchanged");
            s = Sequence.Example(1);
            s.SeparateY = true;
            s.Y = 100;
            s.Muted = 5;
            s.Detuning = 9;
            Check(s.Calibrate(new V(1,1,1)) == new V(0,100,9), "mute keeps static detuning");
            s.Sweep = Sweep.Paired;
            s.Count = 87;
            s.Gaussian = true;
            var a = s.Members();
            Check(a.SequenceEqual(s.Members()) && a.Select(p=>p.Y).Distinct().Count()==87, "repeatable paired errors");
            Near(a.Average(v=>v.X),1,"center");
            s = new Sequence { Input = Read("0,1,2,3\n.01,8,4,2\n.1,1,8,5"), Normalized = false,
                Mode = Sampling.Linear, Detuning = 2, GlobalGain = true,
                Sweep = Sweep.Custom, Custom = new[] {new V(2,1,1)} };
            var r = new SpinRun(s);
            Check(r.Applied(0,default(ReferenceFrame),0)==new V(2,4,9),"global gain excludes offsets");
            foreach (bool old in new[] {false,true})
            {
                s.PositiveHamiltonian = old;
                r = new SpinRun(s);
                foreach (double u in new[] {0,.00321,.06,.098765,.1})
                {
                    var frame = new ReferenceFrame(true,246);
                    Near((r.Unitary(u,frame).Apply(s.StartVector) - r.MemberAt(u,0,frame)).Length,0,"spinor and vector");
                }
            }
            var cycle = new Sequence { Input = Read("0,1,0,0\n.001,1,0,0") };
            var turn = new SpinRun(cycle);
            Near(turn.Unitary(.001,default(ReferenceFrame)).W,-1,"signed 2π");
            Near(turn.Unitary(.001,default(ReferenceFrame)).Match(Propagator.Identity),1,"global phase");
            var example = LabExample();
            example.Plots.Clear();
            example.Plots.Add(Channel.XYZ);
            var combined = new PlotLayout(example,640,168);
            Check(combined.Cursor(.0005,false).Marks.Count(m=>m.Radius==3.2)==3,"three combined plot cursors");
            var lens = new Projection(example.View,null,null);
            V picked;
            Check(lens.Pick(lens.Project(new V(0,0,1)),out picked) && (picked-new V(0,0,1)).Length<1e-8,
                "camera inverse picking");
            Check(!lens.Pick(new System.Windows.Point(-10,20),out picked), "no picking outside sphere");
            example.Active.Trail = Trail.History;
            example.Active.Forecast = example.Active.FieldArrow = example.Active.AxisGuide = true;
            example.Active.Pin = new SpinRun(Sequence.Inversion(true));
            example.WavePlacement = 1;
            var page = new ExportPage(example,false,true);
            Check(page.Height==955 && page.Cursor.Marks.Any(m=>m.Dashed),"pinned program below chart");
            Project.WriteFile(Path.GetFullPath("out/pulse-page.svg"),x=>Export.Svg(page,x,100));
            Project.WriteFile(Path.GetFullPath("out/pulse-page.png"),x=>Export.Png(page,x,720));
            var cursors=page.Cursor.Marks.Where(m=>m.Weight==1.2 && m.Points.Length==2).ToArray();
            Near(cursors.First().Points[0].X,cursors.Last().Points[0].X,"waveforms share plot timeline");
            Project.WriteFile(Path.GetFullPath("out/pulse-page.pdf"),x=>Export.Pdf(page,x,100));
            using (var bytes=new MemoryStream())
            {
                new Animation(example,320,new FramePlan(MovieFormat.Gif,.5,8),false,true).Write(bytes,i=>{});
                bytes.Position=0;
                var codec=new System.Windows.Media.Imaging.GifBitmapDecoder(bytes,
                    System.Windows.Media.Imaging.BitmapCreateOptions.None,System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
                Check(codec.Frames.Count==4 && codec.Frames[0].PixelHeight==page.PixelHeight(320),"wave program GIF frames");
            }
            example.WavePlacement = 2;
            example.Plots.Clear();
            page = new ExportPage(example);
            Check(page.Height==640 && page.Sphere.Marks.Any(m=>m.Text=="u"),"inset in sphere artwork");
            Project.WriteFile(Path.GetFullPath("out/pulse-inset.png"),x=>Export.Png(page,x,720));
            using (var bytes=new MemoryStream())
            {
                new Animation(example,320,new FramePlan(MovieFormat.PngSequence,.5,8),true).Write(bytes,i=>{});
                bytes.Position=0;
                using (var zip=new System.IO.Compression.ZipArchive(bytes,System.IO.Compression.ZipArchiveMode.Read))
                    Check(zip.Entries.Count==4 && zip.Entries.All(z=>z.Length>1000),"wave inset PNG animation");
            }
            example.Frame = new ReferenceFrame(true,1e8);
            example.Validate();
            Check(Projection.Compose(example).Marks.Any(m=>m.Points.Length>60 && m.Weight==2.65),"dense lab local turns");
            var shelf = new PulseLibrary(Path.GetFullPath("out/pulse-test"));
            var study = EchoFigure();
            study.Layers.Add(Example().Active);
            study.Active.Pin=example.Active.Pin;
            shelf.Put("Demo",study,true);
            Check(shelf.Names().Contains("Demo") && shelf.Get("Demo").Layers.Count==1,"single layer in library");
            shelf.Put(null,example,true);
            Check(shelf.Get(null).Active.Pin!=null,"draft includes reference");
            Invalid(()=>shelf.Put("../bad",study,false));
            var recovered = new Editor(null,Bloch.Example.Create(),Path.GetFullPath("out/pulse-test"));
            ((System.Windows.Controls.Button)recovered.Root.FindName("Simulate")).RaiseEvent(
                new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            Check(recovered.Scene.Active.Pin!=null && recovered.Scene.Frame.Hz==1e8 &&
                recovered.Scene.Active.Run.Sequence.Duration==example.Duration,"restore draft into Simulate");
            var spin=Sequence.Inversion(false);
            spin.Mode=Sampling.Hold;
            var basis=new SpinRun(spin);
            foreach (int n in new[] {0,1,2})
            {
                var probe=spin.Copy();
                probe.Initial=Sequence.Inputs[n];
                var single=new SpinRun(probe);
                Near((basis.Unitary(.0000123,lab).Apply(probe.Initial)-single.MemberAt(.0000123,0,lab)).Length,0,
                    "probe U(t) agrees with XYZ");
            }
            var direct = spin.Copy();
            direct.SeparateY=true;
            direct.Y=12345;
            direct.Linked=false;
            direct.Z=3322;
            for(int shape=0;shape<Sequence.Shapes.Length;shape++)
            {
                direct.ApplyShape(shape);
                var before=new SpinRun(direct).Final(0);
                direct.ConvertUnits(false);
                Near((before-new SpinRun(direct).Final(0)).Length,0,"shape is invariant under unit conversion");
                direct.ConvertUnits(true);
            }
            var f = EchoFigure();
            var q = Sequence.Inversion(false);
            q.Probe = 2; q.Hidden = 3; q.Muted = 6; q.SeparateY = true;
            f.Active.Pin = new SpinRun(q);
            f.Active.Inspect = 11;
            f.Active.Forecast = f.Active.FieldArrow = f.Active.AxisGuide = true;
            using (var data = new MemoryStream())
            {
                Project.Save(f,data); data.Position = 0;
                var l = Project.Load(data).Active;
                Check(l.Pin.Sequence.Probe == 2 && l.Pin.Sequence.Muted == 6 && l.Pin.Sequence.Hidden == 3 &&
                    l.Pin.Sequence.SeparateY && l.Forecast && l.FieldArrow && l.AxisGuide && l.Inspect==11,"pulse settings retained");
            }
        }
    }
}

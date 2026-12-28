using System;
using System.IO;
using System.Linq;
using V = System.Windows.Media.Media3D.Vector3D;

namespace Bloch
{
    static partial class Tests
    {
        // Independent lab integration using only the real X coil or two
        // quadrature coils. No rotating-frame transformation of the drive.
        static V LabReference(Sequence s, double hz, V member, double end)
        {
            double sign = s.PositiveHamiltonian ? -1 : 1;
            var v = new ReferenceFrame(true,hz).At(s.StartVector,s.Input.Start);
            for (int j = 1; j < s.Input.Count && s.Input.Time(j-1)<end; ++j)
            {
                double start = s.Input.Time(j-1), until = Math.Min(s.Input.Time(j),end);
                int n = (int)Math.Ceiling(160000*(until-start)/s.Duration);
                double dt = (until-start)/n;
                for (int i=0; i<n; ++i)
                {
                    double t = start + (i+.5)*dt;
                    double p = 2*Math.PI*((s.Resonant ? hz : s.CarrierHz)*t + s.PhaseDegrees/360);
                    V e = s.Calibrate(s.Input.Sample(t,s.Mode));
                    double x = member.X*(e.X*Math.Cos(p)+e.Y*Math.Sin(p));
                    double y = member.X*(e.Y*Math.Cos(p)-e.X*Math.Sin(p));
                    double z = sign*2*Math.PI*hz + e.Z + member.Y;
                    V b = s.Drive == DriveModel.Linear ? new V(2*x,0,z) : new V(x,y,z);
                    v = SpinRun.Rotate(v,b,dt*sign);
                }
            }
            return v;
        }

        static void DriveChecks()
        {
            var ideal = new SpinRun(Sequence.IdealEcho());
            var echo = new SpinRun(Sequence.Example(3));
            Check(ideal.Members.SequenceEqual(echo.Members) && ideal.Mean.End == echo.Mean.End,"identical echo conditions");
            Near(echo.Value(.001).Length,.9923765889328743,"finite-pulse echo");
            Near(ideal.Value(.001).X,1,"perfect ideal echo");
            var csv = new CsvTable(new StringReader(Editor.DataCsv(ideal,0)),true);
            Check(csv.IdealPi && csv.Header && csv.Count==402,"ideal event survives control CSV roundtrip");
            Check(!new CsvTable(new StringReader(Editor.DataCsv(echo,0)),true).IdealPi,"no implicit ideal pulse");
            int mid = ideal.Mean.Index(.0005);
            Check(ideal.FlipsAt(mid) && ideal.Spin(0,mid-1,.0005-1e-12).Y * ideal.Spin(0,mid,.0005).Y < 0,
                "instantaneous midpoint rotation");
            for (int i=0; i<ideal.Members.Length; ++i)
                Near((ideal.Final(i)-ideal.Sequence.Initial).Length,0,"every isochromat refocuses");
            var q = Sequence.IdealEcho();
            q.Input = Read("0,0,0,0\n.00035,0,0,0\n.001,0,0,0");
            var split = new SpinRun(q);
            Near(split.Value(.001).X,1,"insert an off-grid ideal pulse");
            Near((split.Unitary(.0005,default(ReferenceFrame)).Apply(q.StartVector)-split.MemberAt(.0005,0,default(ReferenceFrame))).Length,
                0,"ideal pulse rotates spinor at event");
            var s = new Sequence { Normalized=false, Mode=Sampling.Linear, Resonant=false, CarrierHz=1370, PhaseDegrees=27,
                Input=Read("0.00013,3070,290,-110\n0.00041,1750,6830,-170\n0.001,1210,-710,120"),
                Sweep=Sweep.Custom, Custom=new[]{new V(.78,-260,3),new V(1.1,490,1)} };
            var frame = new ReferenceFrame(true,1250);
            foreach (bool legacy in new[] { false, true })
            foreach (var mode in new[] { DriveModel.Circular, DriveModel.Linear, DriveModel.Rwa })
            {
                s.Drive=mode;
                s.PositiveHamiltonian=legacy;
                var r = new SpinRun(s,larmorHz:frame.Hz);
                foreach (double at in new[]{ .0006261,.001 })
                {
                    V actual=r.MemberAt(at,1,frame);
                    V expected=LabReference(s,frame.Hz,s.Custom[1],at);
                    Check((actual-expected).Length<1e-7,"independent lab dynamics "+mode+" "+(actual-expected).Length);
                    Near((r.Unitary(at,frame,1).Apply(s.Initial)-actual).Length,0,"signed unitary agrees with drive");
                    Near(actual.Length,1,"norm preservation");
                    Near((r.Value(at)-(.75*r.MemberAt(at,0,default(ReferenceFrame))+.25*r.MemberAt(at,1,default(ReferenceFrame)))).Length,0,
                        "ensemble propagation");
                }
                if (mode==DriveModel.Linear)
                {
                    Near((r.Rwa.Final(1)-LabReferenceRotating(s,frame,1)).Length,0,"co-rotating reference");
                    Check(r.RwaAngle(.001)>1,"linear and RWA differ in strong field");
                    Check(r.Applied(.000551,frame,1).Y==0,"linearly polarized along lab X");
                    var q2 = s.Copy();
                    q2.PhaseDegrees=48;
                    var changed = new SpinRun(q2,r,larmorHz:frame.Hz);
                    Check(changed.Reused==0 && (r.Final(1)-changed.Final(1)).Length>.01,"phase invalidates prefix");
                    Check(new SpinRun(s,r,larmorHz:1400).Reused==0,"Larmor invalidates prefix");
                    Check(new SpinRun(s,r,larmorHz:frame.Hz).Reused==r.Mean.Count-1,"unchanged drive reuses prefix");
                }
            }
            s=Sequence.Inversion(false);
            s.Drive=DriveModel.Linear;
            var weak=new SpinRun(s);
            Near(weak.Rwa.Final(0).Z,-1,"RWA inversion");
            Check(weak.RwaAngle(s.Duration)<.05,"weak drive convergence");
            var strong=new SpinRun(s,larmorHz:13000);
            var high=s.Copy();
            high.Accuracy=Integration.High;
            var exact=new SpinRun(high,larmorHz:13000);
            var lab=new ReferenceFrame(true,13000);
            Check(strong.RwaAngle(s.Duration)>10 && (strong.Final(0)-exact.Final(0)).Length<1e-6,"RWA breakdown and accuracy convergence");
            Check((exact.MemberAt(s.Duration,0,lab)-LabReference(s,lab.Hz,exact.Members[0],s.Duration)).Length<1e-8,"strong linear drive in lab");
            var f=new Figure {Frame=lab,Time=1e-5};
            var l=new Layer {Name="Linear",ShowRwa=true,Pin=strong};
            l.SetRun(exact);
            f.Layers.Add(l);
            using (var stream=new MemoryStream())
            {
                Project.Save(f,stream);
                stream.Position=0;
                var loaded=Project.Load(stream);
                var stored=loaded.Active.Run;
                Check(loaded.Active.ComparingRwa && stored.Sequence.Accuracy==Integration.High &&
                    stored.Sequence.Drive==DriveModel.Linear && loaded.Active.Pin.Sequence.Drive==DriveModel.Linear,
                    "restore drive, reference and overlay");
                Near((stored.Final(0)-exact.Final(0)).Length,0,"drive motion on reopen");
                loaded.Frame=new ReferenceFrame(false,14000);
                loaded.SyncDrives();
                Check(loaded.Active.Pin.LarmorHz==14000 && loaded.Active.Run.LarmorHz==14000 &&
                    (loaded.Active.Run.Final(0)-exact.Final(0)).Length>.01,"shared Larmor changes both runs");
                var active=loaded.Active.Run;
                loaded.Frame=new ReferenceFrame(true,14000);
                loaded.SyncDrives();
                Check(active==loaded.Active.Run,"display toggle does not change physics");
            }
            Invalid(()=>new SpinRun(s,larmorHz:1e12));
            DriveFigures();
        }

        static Figure DriveExample()
        {
            var s = Sequence.Inversion(true);
            s.Drive=DriveModel.Linear;
            var f = new Figure {Frame=new ReferenceFrame(false,1e6),Time=.91e-6,RunSeconds=5};
            var l = new Layer {Name="Linear drive",ShowRwa=true,Forecast=true};
            l.SetRun(new SpinRun(s,larmorHz:f.Frame.Hz));
            f.Layers.Add(l);
            f.Plots.AddRange(new[] { Channel.XYZ, Channel.RwaAngle });
            return f;
        }

        static void DriveFigures()
        {
            var f=DriveExample();
            var run=f.Active.Run;
            var page=new ExportPage(f,false,true);
            var original=f.Copy();
            original.Plots.Clear();
            original.Active.SetRun(new SpinRun(Sequence.IdealEcho()));
            using (var memory=new MemoryStream())
            {
                Project.Save(original,memory);
                memory.Position=0;
                var roundTrip=Project.Load(memory).Active.Run;
                Check(roundTrip.Sequence.IdealPi && roundTrip.Value(.001).X>.999999,"ideal echo project preserves refocusing");
                memory.Position=0;
                var old=System.Xml.Linq.XDocument.Load(memory);
                old.Root.SetAttributeValue("version","4");
                var seq=old.Root.Element("layer").Element("sequence");
                foreach (var key in new[] {"drive","phaseDegrees","resonant","carrierHz","idealPi","showRwa","accuracy"})
                    seq.Attribute(key).Remove();
                memory.SetLength(0);
                old.Save(memory);
                memory.Position=0;
                var v4=Project.Load(memory);
                Check(v4.Active.Run.Sequence.Drive==DriveModel.Circular && !v4.Active.Run.Sequence.IdealPi &&
                    v4.Frame.Hz==original.Frame.Hz && !v4.Active.ShowRwa,"legacy project uses resonant circular drive");
            }
            Check(page.Sphere.Marks.Any(m=>m.Dashed && m.Stroke==new Palette(f).Polar && m.Points.Length>3),
                "RWA comparison overlay in exported artwork");
            Check(page.Chart.Marks.Any(m=>m.Text=="RWA") && page.Cursor.Marks.Any(m=>m.Radius==3.7),
                "angular deviation chart and playhead");
            Project.WriteFile(Path.GetFullPath("out/Linear-drive.bloch"),stream=>Project.Save(f,stream));
            Project.WriteFile(Path.GetFullPath("out/Linear-drive.png"),stream=>Export.Png(page,stream,760));
            Project.WriteFile(Path.GetFullPath("out/Linear-drive.svg"),stream=>Export.Svg(page,stream,88));
            Project.WriteFile(Path.GetFullPath("out/Linear-drive.pdf"),stream=>Export.Pdf(page,stream,88));
            var shot = new Animation(f,320,new FramePlan(MovieFormat.Gif,.5,10),false,true);
            Project.WriteFile(Path.GetFullPath("out/Linear-drive.gif"),stream=>shot.Write(stream,i=>{}));
            var sample=shot.Sample(3);
            Near(sample.Active.Run.RwaAngle(sample.Time),run.RwaAngle(sample.Time),"export RWA clock");
            double rotatedY=page.Cursor.Marks.Single(m=>m.Radius==3.7).Points[0].Y;
            f.Frame=new ReferenceFrame(true,f.Frame.Hz);
            Near(new ExportPage(f,false,true).Cursor.Marks.Single(m=>m.Radius==3.7).Points[0].Y,
                rotatedY,"angle invariant under a common lab rotation");
            var lab=ReadControls(Editor.DataCsv(run,1,f.Frame));
            Check(Enumerable.Range(0,lab.Count).All(i=>lab.At(i).Y==0),"no transverse Y from a lab X coil");
            var pulse = Sequence.Inversion(false);
            pulse.Drive = DriveModel.Linear;
            var r = new SpinRun(pulse,larmorHz:20000);
            var field = new ReferenceFrame(false,r.LarmorHz).Fields(pulse);
            Near(field.At(0).X,2*pulse.XY,"linear field doubles calibrated amplitude");
            Near(field.Sample(pulse.Duration/4,Sampling.Linear).Length,0,"linear field null");
            var dense=Sequence.Example(1);
            dense.Drive=DriveModel.Linear;
            var clock=System.Diagnostics.Stopwatch.StartNew();
            var one=new SpinRun(dense);
            Console.WriteLine("1 ms linear drive at 10 MHz: {0} ms, {1} points",clock.ElapsedMilliseconds,one.Mean.Count);
            Check(one.Mean.Count>60000 && one.Final(0).Z<-.99999,"default RF pulse remains usable at 10 MHz");
            var compact=new Layer {Name="Dense"};
            compact.SetRun(one);
            Check(compact.TrailPath(default(ReferenceFrame),1).Count < one.Mean.Count/5,"subpixel sphere simplification");
            dense.Sweep=Sweep.Rabi;
            clock.Restart();
            var batch=new SpinRun(dense);
            Console.WriteLine("41 spins at 10 MHz: {0} ms, {1} cached samples",clock.ElapsedMilliseconds,batch.StoredSamples);
            Check(batch.StoredSamples<=1600000 && batch.StoredSamples<batch.Mean.Count*41,"bounded spin cache");
            foreach (double t in new[] {.00033,.00054123,.0007499999,.001})
                Near((batch.MemberAt(t,20,default(ReferenceFrame))-one.Value(t)).Length,0,"recover intermediate trajectory");
            var member=batch.MemberTrack(20);
            Near((member.At(member.Count-1)-one.Final(0)).Length,0,"expanded inspection track");
            var second=new SpinRun(dense,batch);
            Near((second.Value(.00050013)-batch.Value(.00050013)).Length,0,"checkpoint reuse");
            var full=new ReferenceFrame(true,1e7);
            Check(full.Path(one.Mean,one.Value,true).Count<=Track.Limit,"dense lab simulation fits");
            Check(new ReferenceFrame(false,1e7).Fields(dense).Count>150000,"resolve rotating counter-rotation");
            var e=EchoFigure();
            e.Active.SetRun(new SpinRun(Sequence.IdealEcho()));
            e.WavePlacement=1;
            var ideal=new ExportPage(e,false,true);
            Check(ideal.Cursor.Marks.Any(m=>m.Text=="πₓ") && ideal.Chart.Marks.Any(m=>m.Text=="πₓ"),
                "ideal event marked in program and field plots");
        }

        static V LabReferenceRotating(Sequence s, ReferenceFrame frame, int i)
        {
            var co=s.Copy();
            co.Drive=DriveModel.Circular;
            return new SpinRun(co,larmorHz:frame.Hz).Final(i);
        }
    }
}

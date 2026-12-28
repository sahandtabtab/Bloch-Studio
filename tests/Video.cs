using System;
using System.IO;
using System.Text;

namespace Bloch
{
    static partial class Tests
    {
        static int BigEndian(byte[] data, int offset)
        {
            return (data[offset] << 24) | (data[offset + 1] << 16) | (data[offset + 2] << 8) | data[offset + 3];
        }

        // Optional because Windows installations without Media Foundation can still
        // use all other formats. Inspect the resulting container, not just the writer.
        static void VideoChecks()
        {
            var f = Bloch.Example.Create();
            f.Plots.AddRange(new[] { Channel.X, Channel.Y, Channel.Z });
            var plan = new FramePlan(MovieFormat.Mp4, 1.25, 7);
            Invalid(() => new Animation(f, 321, plan, false));
            Invalid(() => new Animation(f, 4096, plan, false, true));
            var clip = new Animation(f, 640, plan, false, true);
            var path = Path.GetFullPath("out/video.mp4");
            int count = 0;
            clip.WriteFile(path, i => count = i);
            CheckMovie(path, plan, count);
            var bytes = new FileInfo(path).Length;
            try { clip.WriteFile(path, i => { if (i == 2) throw new OperationCanceledException(); }); }
            catch (OperationCanceledException) { }
            Check(new FileInfo(path).Length == bytes, "cancel preserves existing movie");

            plan = new FramePlan(MovieFormat.Mp4, 15.13, 23.976);
            path = Path.GetFullPath("out/fractional.mp4");
            new Animation(f, 128, plan, false).WriteFile(path, i => count = i);
            CheckMovie(path, plan, count);

            plan = new FramePlan(MovieFormat.Mp4, f.PlaybackSeconds, 60);
            path = Path.GetFullPath("out/example.mp4");
            new Animation(f, 640, plan, false, true).WriteFile(path, i => count = i);
            CheckMovie(path, plan, count);

            f.Angles = true;
            f.Plots.Clear();
            f.Plots.AddRange(new[] { Channel.Theta, Channel.Phi });
            path = Path.GetFullPath("out/angles.mp4");
            new Animation(f, 720, plan, false, true).WriteFile(path, i => count = i);
            CheckMovie(path, plan, count);
            path = Path.GetFullPath("out/Spin-echo.mp4");
            new Animation(EchoFigure(), 720, plan, false, true).WriteFile(path, i => count = i);
            CheckMovie(path, plan, count);
            var pulse=LabExample();
            pulse.Active.Pin=new SpinRun(Sequence.Example(1));
            pulse.Active.FieldArrow=pulse.Active.Forecast=true;
            pulse.Active.Trail=Trail.History;
            pulse.Angles=false;
            pulse.Plots.Clear();
            pulse.Plots.Add(Channel.XYZ);
            var sampler=new FramePlan(MovieFormat.Mp4,2.5,30);
            foreach (int placement in new[] {1,2})
            {
                pulse.WavePlacement=placement;
                path=Path.GetFullPath("out/Program-"+placement+".mp4");
                new Animation(pulse,640,sampler,false,placement==1).WriteFile(path,i=>count=i);
                CheckMovie(path,sampler,count);
            }
            path = Path.GetFullPath("out/Linear-drive.mp4");
            new Animation(DriveExample(),640,sampler,false,true).WriteFile(path,i=>count=i);
            CheckMovie(path,sampler,count);
            path = Path.GetFullPath("out/Lab-frame.mp4");
            new Animation(LabExample(), 720, plan, false, true).WriteFile(path, i => count = i);
            CheckMovie(path, plan, count);
        }

        static void CheckMovie(string path, FramePlan plan, int count)
        {
            var bytes = File.ReadAllBytes(path);
            string text = Encoding.ASCII.GetString(bytes);
            Check(count == plan.Count && text.Contains("ftyp") && text.Contains("avc1") && text.Contains("mdat"), "MP4 with AVC video");
            int header = text.IndexOf("mvhd", StringComparison.Ordinal);
            int samples = text.IndexOf("stsz", StringComparison.Ordinal);
            Check(header > 0 && samples > 0 && BigEndian(bytes, samples + 12) == count, "encoded MP4 sample count");
            double duration = BigEndian(bytes, header + 20) / (double)BigEndian(bytes, header + 16);
            Console.WriteLine("MP4: {0} frames, {1} seconds, {2} bytes", count, duration, bytes.Length);
            Check(Math.Abs(duration - plan.Seconds) < .001, "total MP4 duration");
        }
    }
}

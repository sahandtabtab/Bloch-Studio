using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;

namespace Bloch
{
    static partial class Tests
    {
        // Includes WPF layout and drawing commands. No monitor, GPU presentation or disk I/O.
        static void Benchmark()
        {
            var demo = Bloch.Example.Create();
            demo.Plots.Add(Channel.X);
            MeasureFrames("Example", demo);
            var moving = demo.Copy();
            moving.Orbit();
            MeasureFrames("Orbit", moving);
            var dense = demo.Copy();
            var data = demo.Active.Data;
            var times = Enumerable.Range(0, 50001).Select(i => i / 5000.0).ToArray();
            dense.Active.Data = new Track(times, times.Select(t => data.Sample(t, Sampling.Linear)));
            MeasureFrames("50k samples", dense);
            demo.Plots.AddRange(new[] { Channel.Y, Channel.Z });
            MeasureFrames("Three panels", demo);
        }

        static void MeasureFrames(string name, Figure figure)
        {
            var editor = new Editor(null, figure);
            var root = editor.Root;
            Action<int> frame = index => {
                editor.Seek(5 + index / 60.0);
                root.Measure(new Size(1400, 880));
                root.Arrange(new Rect(0, 0, 1400, 880));
                root.UpdateLayout();
            };
            for (int i = 0; i < 30; i++) frame(i);
            double[] ms = new double[240];
            var timer = new Stopwatch();
            int collections = GC.CollectionCount(0);
            for (int i = 0; i < ms.Length; ++i)
            {
                timer.Restart();
                frame(i);
                ms[i] = timer.Elapsed.TotalMilliseconds;
            }
            Array.Sort(ms);
            Console.WriteLine(string.Format(Numbers.Invariant, "{0}: median {1:F3} ms, p95 {2:F3} ms, GC0 {3}",
                name, ms[120], ms[227], GC.CollectionCount(0) - collections));
        }
    }
}

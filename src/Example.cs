using System;
using System.Linq;
using V = System.Windows.Media.Media3D.Vector3D;

namespace Bloch
{
    // A pair of synthetic plotting fixtures, independent of any experiment or physics solver.
    static class Example
    {
        static Track Curve(int intervals, bool sparse)
        {
            var times = Enumerable.Range(0, intervals + 1).Select(i => i * 10.0 / intervals).ToArray();
            return new Track(times, times.Select(t => {
                double s = t / 10;
                double polar = Math.PI * s, angle = 11.7 * s - 6.07, length = 1;
                if (sparse)
                {
                    angle += .14 * Math.Cos(9 * t) - .11;
                    polar += .06 * Math.Sin(7 * t);
                    length -= .055 + .03 * Math.Sin(4 * t);
                }
                double r = length * Math.Sin(polar);
                return new V(r * Math.Cos(angle), r * Math.Sin(angle), length * Math.Cos(polar));
            }));
        }

        public static Figure Create()
        {
            var figure = new Figure { Demo = true, Time = 6.8, Channel = Channel.X };
            figure.Layers.Add(new Layer { Name = "Simulation", Sampling = Sampling.Linear, Data = Curve(600, false) });
            figure.Layers.Add(new Layer { Name = "Experiment", Stroke = Stroke.Points, Color = 1,
                Arrow = false, Tip = false, Data = Curve(30, true) });
            return figure;
        }
    }
}

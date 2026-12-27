using System;
using System.IO;

namespace Bloch
{
    enum MovieFormat { Gif, PngSequence, Mp4 }

    // Distribute a whole number of frame starts across a full playback, excluding
    // the right boundary. Timing stays independent of both input rows and preview.
    sealed class FramePlan
    {
        public readonly MovieFormat Format;
        public readonly int Count;
        readonly long units, ticksPerUnit;
        public double Seconds { get { return units * ticksPerUnit / (double)TimeSpan.TicksPerSecond; } }
        public double Rate { get { return Count / Seconds; } }

        public FramePlan(MovieFormat format, double seconds, double fps)
        {
            Format = format;
            bool gif = format == MovieFormat.Gif;
            Numbers.Range(fps, 1, gif ? 50 : 120, "Frames per second");
            if (!(seconds > 0) || double.IsInfinity(seconds))
                throw new InvalidDataException("Enter a positive duration in seconds.");
            // GIF stores delays in centiseconds. MP4 uses Media Foundation's 100 ns units.
            ticksPerUnit = gif ? 100000 : 1;
            double frames = Math.Round(seconds * fps, MidpointRounding.AwayFromZero);
            if (frames > 100000) throw new InvalidDataException("Choose a duration and frame rate giving at most 100,000 frames.");
            units = (long)Math.Round(seconds * TimeSpan.TicksPerSecond / ticksPerUnit, MidpointRounding.AwayFromZero);
            if (units == 0) throw new InvalidDataException("Duration is shorter than the format's time resolution.");
            Count = Math.Max(1, (int)frames);
            if (gif) Count = Math.Min(Count, Math.Max(1, (int)(units / 2)));
        }

        long Boundary(int i)
        {
            // Round absolute boundaries, so per-frame rounding never accumulates.
            return (long)Math.Round(units * (double)i / Count, MidpointRounding.AwayFromZero);
        }

        public long Ticks(int i) { return Boundary(i) * ticksPerUnit; }
        public static int VideoHeight(double height) { return 2 * (int)Math.Ceiling(height / 2); }

        public double Fraction(int i)
        {
            return Format == MovieFormat.Gif ? Boundary(i) / (double)units : (double)i / Count;
        }
    }
}

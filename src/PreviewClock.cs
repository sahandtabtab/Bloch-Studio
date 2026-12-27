using System;

namespace Bloch
{
    // Filter uneven UI callback intervals, never data or rendered images. The feedback
    // term locks progress to elapsed wall time even when the refresh rate changes.
    sealed class PreviewClock
    {
        double last, position, period;

        public void Reset()
        {
            last = position = 0;
            period = 1.0 / 60;
        }

        public double Advance(double elapsed)
        {
            double dt = elapsed - last;
            last = elapsed;
            if (dt >= .1 || position == 0)
            {
                // After a stall (e.g. restoring a minimized window) seek straight to now.
                position = elapsed;
                return position;
            }
            // A delayed paint should not set the pace of the next several frames.
            // Limit its influence on the period estimate, then pay back the elapsed
            // time gradually. The playhead remains within 72 ms of wall time.
            period += (Math.Min(dt, .050) - period) * .075;
            double predicted = position + period;
            position = Math.Max(position, Numbers.Clamp(predicted + .1 * (elapsed - predicted),
                elapsed - .072, elapsed + .012));
            return position;
        }
    }
}

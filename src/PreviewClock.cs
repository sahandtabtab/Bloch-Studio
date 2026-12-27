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
            period += (dt - period) * .1;
            double predicted = position + period;
            position = Math.Max(position, Numbers.Clamp(predicted + .15 * (elapsed - predicted),
                elapsed - .040, elapsed + .012));
            return position;
        }
    }
}

using System;

namespace FartCaptain
{
    internal static class FlightMath
    {
        // Cap additional acceleration at 25 m/s² and a tap's additional delta-v at 8 m/s.
        internal static float ExtraThrust(float originalMagnitude, float multiplier, float mass, bool impulse)
        {
            if (float.IsNaN(originalMagnitude) || float.IsInfinity(originalMagnitude) ||
                float.IsNaN(multiplier) || float.IsInfinity(multiplier) || mass <= 0) return 0;
            return Math.Max(0, Math.Min(originalMagnitude * (Math.Min(20, Math.Max(1, multiplier)) - 1), mass * (impulse ? 8 : 25)));
        }
    }
}

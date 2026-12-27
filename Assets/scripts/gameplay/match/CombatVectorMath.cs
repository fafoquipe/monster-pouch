using System;
using UnityEngine;

namespace MonsterPouch.Gameplay.Match
{
    /// <summary>Shared floating-point operation order for combat vectors.</summary>
    public static class CombatVectorMath
    {
        // Same binary32 constant as Mathf.Deg2Rad; its precision is part of the contract.
        const float RadiansPerDegree = 0.0174532924f;

        /// <summary>Scale authored degrees in binary64, then round radians once to binary32.</summary>
        public static float DegreesToRadians(float degrees, int multiple = 1)
            => (float)((double)multiple * degrees * RadiansPerDegree);

        /// <summary>
        /// Rotate a binary32 vector by a binary32 angle in radians, without normalizing it.
        /// Sine/cosine are evaluated by System.Math in binary64, then rounded to binary32.
        /// Each binary32 input is widened before multiplication; each component is rounded
        /// to binary32 only after its binary64 sum/difference. Do not replace this with
        /// Mathf/MathF or binary32 products: those have a different rounding contract.
        /// </summary>
        public static Vector2 RotateRadians(Vector2 direction, float radians)
        {
            float cosine = (float)Math.Cos((double)radians);
            float sine = (float)Math.Sin((double)radians);
            double x = (double)direction.x * cosine - (double)direction.y * sine;
            double y = (double)direction.x * sine + (double)direction.y * cosine;
            return new Vector2((float)x, (float)y);
        }
    }
}

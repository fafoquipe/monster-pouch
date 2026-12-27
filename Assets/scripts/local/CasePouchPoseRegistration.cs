using UnityEngine;
namespace MonsterPouch.Local
{
    // Alpha-bound registration only. No resampling, scaling or deformation.
    // Keep each drawing on the closed pose centre/base despite sheet export drift.
    static class CasePouchPoseRegistration
    {
        static readonly Vector2[] aireola = { new Vector2(0.000000000f, 0.000000000f), new Vector2(0.000797448f, 0.000000000f), new Vector2(0.000797448f, 0.001594896f), new Vector2(0.000797448f, 0.001594896f) };
        static readonly Vector2[] aquarion = { new Vector2(0.000000000f, 0.000000000f), new Vector2(0.011961722f, 0.000000000f), new Vector2(0.002392344f, 0.006379585f), new Vector2(0.007177033f, 0.007974482f) };
        static readonly Vector2[] blue = { new Vector2(0.000000000f, 0.000000000f), new Vector2(0.010366826f, 0.000000000f), new Vector2(0.000797448f, 0.007974482f), new Vector2(0.006379585f, 0.009569378f) };
        static readonly Vector2[] geothar = { new Vector2(0.000000000f, 0.000000000f), new Vector2(0.008771930f, 0.000000000f), new Vector2(0.001594896f, 0.006379585f), new Vector2(0.005582137f, 0.006379585f) };
        static readonly Vector2[] naturalis = { new Vector2(0.000000000f, 0.000000000f), new Vector2(0.011164274f, 0.000000000f), new Vector2(-0.000797448f, 0.001594896f), new Vector2(0.010366826f, 0.001594896f) };
        static readonly Vector2[] royal = { new Vector2(0.000000000f, 0.000000000f), new Vector2(0.000000000f, 0.000000000f), new Vector2(0.000000000f, 0.000000000f), new Vector2(0.000000000f, 0.000000000f) };
        static readonly Vector2[] volkanar = { new Vector2(0.000000000f, 0.000000000f), new Vector2(0.000000000f, 0.001594896f), new Vector2(0.000000000f, 0.041467305f), new Vector2(0.000000000f, 0.041467305f) };
        public static Vector2 Offset(string key, int frame)
        {
            switch (key)
            {
                case "aireola": return aireola[Mathf.Clamp(frame, 0, 3)];
                case "aquarion": return aquarion[Mathf.Clamp(frame, 0, 3)];
                case "blue": return blue[Mathf.Clamp(frame, 0, 3)];
                case "geothar": return geothar[Mathf.Clamp(frame, 0, 3)];
                case "naturalis": return naturalis[Mathf.Clamp(frame, 0, 3)];
                case "royal": return royal[Mathf.Clamp(frame, 0, 3)];
                case "volkanar": return volkanar[Mathf.Clamp(frame, 0, 3)];
                default: return Vector2.zero;
            }
        }
    }
}

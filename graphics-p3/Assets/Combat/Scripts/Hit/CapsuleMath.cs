// Closest points between two line segments, the core of every capsule test here.
// A capsule = segment + radius, so two capsules touch when the segment distance <= r1 + r2.
// (Ericson, Real-Time Collision Detection, 5.1.9.)
using UnityEngine;

namespace Combat
{
    public static class CapsuleMath
    {
        /// <summary>Squared distance between segments p1-q1 and p2-q2; c1, c2 are the closest points.</summary>
        public static float SegmentSegmentSqr(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2, out Vector3 c1, out Vector3 c2)
        {
            const float EPS = 1e-8f;
            Vector3 d1 = q1 - p1, d2 = q2 - p2, r = p1 - p2;
            float a = Vector3.Dot(d1, d1), e = Vector3.Dot(d2, d2), f = Vector3.Dot(d2, r);
            float s, t;

            if (a <= EPS && e <= EPS) { s = t = 0f; }                        // both are points
            else if (a <= EPS) { s = 0f; t = Mathf.Clamp01(f / e); }          // first is a point
            else
            {
                float c = Vector3.Dot(d1, r);
                if (e <= EPS) { t = 0f; s = Mathf.Clamp01(-c / a); }         // second is a point
                else
                {
                    float b = Vector3.Dot(d1, d2);
                    float denom = a * e - b * b;                               // 0 when parallel
                    s = denom > EPS ? Mathf.Clamp01((b * f - c * e) / denom) : 0f;
                    t = (b * s + f) / e;
                    if (t < 0f) { t = 0f; s = Mathf.Clamp01(-c / a); }
                    else if (t > 1f) { t = 1f; s = Mathf.Clamp01((b - c) / a); }
                }
            }
            c1 = p1 + d1 * s;
            c2 = p2 + d2 * t;
            return (c1 - c2).sqrMagnitude;
        }

        /// <summary>Distance from point p to segment a-b.</summary>
        public static float PointSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            float t = ab.sqrMagnitude > 1e-8f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
            return Vector3.Distance(p, a + ab * t);
        }
    }
}

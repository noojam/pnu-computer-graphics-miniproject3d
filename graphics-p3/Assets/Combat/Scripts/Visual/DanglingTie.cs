// A necktie that hangs from the chest and swings with the body (secondary motion): a short chain of
// points simulated with Verlet integration and position constraints.
//
//   integrate   x_next = x + (x - x_prev) * damping + g dt^2      (velocity is implied by the last step)
//   constrain   a few passes of: every link pulled back to its rest length, the top point pinned to
//               the knot, every point pushed back in front of the shirt (a plane in chest space)
//   pose        each segment's joint is placed on its point and turned so its local -Y runs to the
//               next point, its face towards the chest's front
// The body moving, turning, flinching or falling as a ragdoll drags the knot; the rest follows late.
using UnityEngine;

namespace Combat
{
    [DefaultExecutionOrder(80)]   // after the body has been posed this frame
    public class DanglingTie : MonoBehaviour
    {
        [Tooltip("Body part the tie hangs on (the chest)")]
        public Transform chest;
        [Tooltip("The knot, in chest space")]
        public Vector3 anchor = new(0f, 0.44f, 0.125f);
        [Tooltip("Chest-space z of the shirt: the tie never goes behind it")]
        public float chestFront = 0.118f;
        [Tooltip("One joint per segment, its mesh hanging along local -Y")]
        public Transform[] segments = System.Array.Empty<Transform>();
        [Tooltip("Segment length in chest space")]
        public float segmentLength = 0.1f;
        [Range(0.8f, 1f)] public float damping = 0.93f;
        public float gravity = 9.81f;
        [Range(1, 8)] public int iterations = 4;

        Vector3[] p, prev;

        void Init()
        {
            int n = segments.Length + 1;
            p = new Vector3[n];
            prev = new Vector3[n];
            for (int i = 0; i < n; i++)
                p[i] = prev[i] = chest.TransformPoint(anchor + Vector3.down * (segmentLength * i));
        }

        void LateUpdate()
        {
            if (!chest || segments.Length == 0) return;
            if (p == null || p.Length != segments.Length + 1) Init();
            float dt = Mathf.Min(Time.deltaTime, 1f / 30f);
            if (dt <= 0f) return;

            float len = segmentLength * chest.lossyScale.y;
            Vector3 top = chest.TransformPoint(anchor);
            if ((p[0] - top).sqrMagnitude > 4f) Init();   // teleported: start hanging again
            p[0] = prev[0] = top;

            // Verlet step
            Vector3 g = Vector3.down * (gravity * dt * dt);
            for (int i = 1; i < p.Length; i++)
            {
                Vector3 v = (p[i] - prev[i]) * damping;
                prev[i] = p[i];
                p[i] += v + g;
            }

            // constraints
            for (int k = 0; k < iterations; k++)
            {
                for (int i = 1; i < p.Length; i++)
                {
                    Vector3 d = p[i] - p[i - 1];
                    float m = d.magnitude;
                    if (m < 1e-6f) continue;
                    Vector3 corr = d * (1f - len / m);
                    if (i == 1) p[i] -= corr;                      // the knot does not move
                    else { p[i - 1] += corr * 0.5f; p[i] -= corr * 0.5f; }
                }
                for (int i = 1; i < p.Length; i++)
                {
                    Vector3 local = chest.InverseTransformPoint(p[i]);
                    if (local.z >= chestFront) continue;
                    local.z = chestFront;
                    p[i] = chest.TransformPoint(local);
                }
            }

            // pose the segments
            Vector3 front = chest.forward;
            for (int i = 0; i < segments.Length; i++)
            {
                Vector3 dir = p[i + 1] - p[i];
                if (dir.sqrMagnitude < 1e-8f || !segments[i]) continue;
                dir.Normalize();
                Vector3 f = Vector3.ProjectOnPlane(front, dir);
                if (f.sqrMagnitude < 1e-6f) f = Vector3.ProjectOnPlane(chest.up, dir);
                segments[i].SetPositionAndRotation(p[i], Quaternion.LookRotation(f, -dir));
            }
        }
    }
}

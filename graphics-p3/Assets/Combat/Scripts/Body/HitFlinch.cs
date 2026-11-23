// Hit flinch: a damped angular spring on every joint, layered on top of the animation through
// BodyRig.additive. A hit kicks the spring of the part that was struck (and, weaker, the parts up
// the chain to the hips), so the struck part snaps away from the blade and wobbles back.
//
// Per joint i, with the rotation offset θ stored as a rotation vector (axis * angle, joint space):
//   kick:      ω += J · (r̂ × d)        r = hit point − joint position, d = blade direction
//   spring:    ω += (−k θ − c ω) dt     c = 2 ζ √k (ζ < 1: under-damped, overshoots a little)
//   integrate: θ += ω dt                (semi-implicit Euler)
//   output:    additive = AngleAxis(|θ|, θ/|θ|)
// Adding rotation vectors is a small-angle approximation; |θ| is clamped to maxAngle.
using UnityEngine;

namespace Combat
{
    [DefaultExecutionOrder(-10)]   // writes rig.additive before BodyAnimator applies the pose (order 0)
    [RequireComponent(typeof(BodyRig), typeof(Health))]
    public class HitFlinch : MonoBehaviour
    {
        [Tooltip("Spring constant (1/s^2). Higher = snappier.")]
        public float stiffness = 140f;
        [Range(0.05f, 1.5f)] public float dampingRatio = 0.35f;
        [Tooltip("Angular velocity (rad/s) given to the struck part per unit of impact.")]
        public float strength = 7f;   // light hit ~ 18 degrees on the struck part, heavy hits hit the clamp
        [Tooltip("How much of the kick each step up the chain keeps.")]
        [Range(0f, 1f)] public float chainFalloff = 0.55f;
        public float maxAngle = 50f;

        BodyRig rig;
        Health health;
        readonly Vector3[] theta = new Vector3[BodyRig.Count];   // rad, joint space
        readonly Vector3[] omega = new Vector3[BodyRig.Count];   // rad/s, joint space

        void Awake()
        {
            rig = GetComponent<BodyRig>();
            health = GetComponent<Health>();
            health.Hit += OnHit;
            health.Revived += Clear;
        }

        void OnHit(HitInfo hit)
        {
            Vector3 d = hit.direction;
            if (d.sqrMagnitude < 1e-6f) return;
            d.Normalize();

            // the struck part, then its parents up to the hips, weaker each step
            float w = 1f;
            for (int b = (int)hit.bone; b >= 0; b = BodyRig.Parent[b])
            {
                Kick(b, hit.point, d, strength * hit.impact * w);
                w *= chainFalloff;
            }
            // whiplash: a blow to the body leaves the head lagging behind
            if (hit.bone == Bone.Spine || hit.bone == Bone.Hips)
                Kick((int)Bone.Head, hit.point, d, -0.5f * strength * hit.impact);
        }

        void Kick(int i, Vector3 point, Vector3 dir, float impulse)
        {
            Transform joint = rig.bones[i];
            Vector3 r = point - joint.position;                         // lever arm
            if (r.sqrMagnitude < 1e-4f) r = -joint.up;
            Vector3 axis = Vector3.Cross(r.normalized, dir);            // the push turns the part about this axis
            omega[i] += joint.InverseTransformDirection(axis) * impulse;
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            float k = stiffness, c = 2f * dampingRatio * Mathf.Sqrt(stiffness);
            float max = maxAngle * Mathf.Deg2Rad;

            for (int i = 0; i < BodyRig.Count; i++)
            {
                omega[i] += (-k * theta[i] - c * omega[i]) * dt;
                theta[i] += omega[i] * dt;
                if (theta[i].magnitude > max) theta[i] = theta[i].normalized * max;

                float a = theta[i].magnitude;
                rig.additive[i] = a > 1e-5f ? Quaternion.AngleAxis(a * Mathf.Rad2Deg, theta[i] / a) : Quaternion.identity;
            }
        }

        public void Clear()
        {
            for (int i = 0; i < BodyRig.Count; i++)
            {
                theta[i] = omega[i] = Vector3.zero;
                rig.additive[i] = Quaternion.identity;
            }
        }
    }
}

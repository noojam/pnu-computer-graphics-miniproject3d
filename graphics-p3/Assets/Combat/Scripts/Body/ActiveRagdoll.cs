// Active ragdoll in pose space: every joint is a damped "muscle" that pulls its body part towards
// the animated pose, while the part itself has inertia - so the whole body follows the animation a
// little loosely: arms lag when you set off and swing on when you stop, a fast swing trails and
// overshoots, the head bobs, a blow knocks the struck part away and it wobbles back.
//
// Per joint i the state is the offset from the animation, a rotation vector θ (axis * angle, in the
// joint's own frame, applied through BodyRig.additive), and its angular velocity ω.
//   muscle (PD)       α = -kp θ - kd ω                       kd = 2 ζ √kp   (ζ < 1: a little wobble)
//   animation lag     α -= α_anim                             the part resists the animation's own
//                                                             angular acceleration (finite differences)
//   inertia           α += (r × -a_joint) / |r|²              a pendulum: the part's centre of mass at r
//                                                             from the joint, pushed by the joint's
//                                                             acceleration (start, stop, turn, roll)
//   hits              ω += J (r̂ × d)                          the struck part and, weaker, its parents
// integrated with semi-implicit Euler in sub-steps of 1/240 s. Muscles tense up during attacks
// (the sword arm stays accurate) and the skill, and go slack when hurt.
// Fatigue: the less stamina the player has left, the looser the whole body gets (weaker, slower
// muscles that swing and lag more), and it firms up again as stamina comes back.
// Gravity is left out on purpose: the animation already shows the pose the muscles hold.
using UnityEngine;

namespace Combat
{
    [RequireComponent(typeof(BodyRig), typeof(Health))]
    public class ActiveRagdoll : MonoBehaviour, BodyRig.IPoseFilter
    {
        public bool simulate = true;
        [Tooltip("0 = almost rigid animation, 1 = very loose")]
        [Range(0f, 1f)] public float floppiness = 0.4f;

        [Header("Muscles")]
        public float baseStiffness = 260f;           // 1/s^2
        [Range(0.05f, 1.5f)] public float damping = 0.45f;
        [Tooltip("How much the joints' accelerations swing the parts (inertia)")]
        public float inertia = 0.3f;
        [Tooltip("How much the parts lag behind the animation's own motion")]
        public float animationLag = 0.85f;
        public float maxAngle = 50f;

        [Header("Fatigue")]
        [Tooltip("0 = rested, 1 = out of stamina. Follows the player's stamina (the Mirror copies it).")]
        [Range(0f, 1f)] public float fatigue;
        [Tooltip("How much fatigue loosens the body (0 = not at all)")]
        [Range(0f, 1.5f)] public float fatigueEffect = 1f;

        [Header("Hits")]
        public float hitStrength = 7f;               // rad/s per unit of impact
        [Range(0f, 1f)] public float chainFalloff = 0.55f;

        // muscle strength per bone (hips is the root and not simulated)
        static readonly float[] Strength = { 0f, 1.4f, 0.9f, 0.8f, 0.65f, 0.8f, 0.7f, 2.6f, 2.2f, 2.6f, 2.2f };
        // centre of mass of each part from its joint, in the part's frame (the right forearm carries the sword)
        static readonly Vector3[] Com =
        {
            Vector3.zero, new(0f, 0.25f, 0f), new(0f, 0.16f, 0f),
            new(0f, -0.15f, 0f), new(0f, -0.15f, 0f), new(0f, -0.15f, 0f), new(0f, -0.25f, 0.35f),
            new(0f, -0.21f, 0f), new(0f, -0.25f, 0.03f), new(0f, -0.21f, 0f), new(0f, -0.25f, 0.03f),
        };

        const float SubStep = 1f / 240f;

        BodyRig rig;
        Health health;
        MeleeAttacker attacker;
        PlayerController player;
        BodyAnimator bodyAnim;
        readonly Vector3[] theta = new Vector3[BodyRig.Count];
        readonly Vector3[] omega = new Vector3[BodyRig.Count];
        readonly Quaternion[] prevTarget = new Quaternion[BodyRig.Count];
        readonly Vector3[] targetVel = new Vector3[BodyRig.Count];
        readonly Vector3[] prevPos = new Vector3[BodyRig.Count];
        readonly Vector3[] prevVel = new Vector3[BodyRig.Count];
        readonly Vector3[] accel = new Vector3[BodyRig.Count];
        bool primed;

        /// <summary>Largest offset from the animation this frame (degrees), for the HUD / tests.</summary>
        public float MaxOffset { get; private set; }

        void Awake()
        {
            rig = GetComponent<BodyRig>();
            health = GetComponent<Health>();
            attacker = GetComponent<MeleeAttacker>();
            player = GetComponent<PlayerController>();
            bodyAnim = GetComponent<BodyAnimator>();
            rig.filter = this;
            health.Hit += OnHit;
            health.Revived += Clear;
        }

        /// <summary>How tired the body is, 0..1, after fatigueEffect (the legs weaken by it too).</summary>
        public float Tired => Mathf.Clamp01(fatigueEffect * Mathf.Pow(Mathf.Clamp01(fatigue), 1.3f));

        void Update()
        {
            if (player && Time.deltaTime > 0f)   // eased, so a roll's stamina cost doesn't snap the body loose
                fatigue = Mathf.Lerp(fatigue, 1f - Mathf.Clamp01(player.Stamina / player.maxStamina), 1f - Mathf.Exp(-5f * Time.deltaTime));
        }

        public void FilterPose(BodyRig r, Quaternion[] target, float dt)
        {
            if (!simulate || health.IsDead || dt <= 0f) return;
            dt = Mathf.Min(dt, 1f / 30f);
            if (!primed) Prime(target);

            float tired = Tired;
            float flop = Mathf.Lerp(floppiness, 1f, 0.85f * tired);
            float stiff = baseStiffness * Mathf.Lerp(3f, 0.5f, flop) * Mathf.Lerp(1f, 0.6f, tired);
            float swing = inertia * (1f + 1.5f * tired), lag = animationLag * (1f + 0.6f * tired);
            float damp = damping * (1f - 0.35f * tired);
            float maxRad = maxAngle * (1f + 0.5f * tired) * Mathf.Deg2Rad;
            int steps = Mathf.Clamp(Mathf.CeilToInt(dt / SubStep), 1, 8);
            float h = dt / steps;
            float scale = rig.Scale;
            float biggest = 0f;

            for (int i = 1; i < BodyRig.Count; i++)
            {
                Transform bone = rig.bones[i];

                // the animation's own angular velocity / acceleration, in the joint's frame
                Quaternion dq = target[i] * Quaternion.Inverse(prevTarget[i]);
                dq.ToAngleAxis(out float ang, out Vector3 axis);
                if (ang > 180f) ang -= 360f;
                Vector3 w = float.IsFinite(axis.x) ? Quaternion.Inverse(target[i]) * (axis * (ang * Mathf.Deg2Rad / dt)) : Vector3.zero;
                Vector3 animAccel = Vector3.ClampMagnitude((w - targetVel[i]) / dt, 300f);
                targetVel[i] = w;
                prevTarget[i] = target[i];

                // the joint's acceleration in the world (smoothed), from its last positions
                Vector3 p = bone.position;
                Vector3 v = (p - prevPos[i]) / dt;
                if ((p - prevPos[i]).sqrMagnitude > 2.25f) v = prevVel[i];         // teleported: ignore
                Vector3 a = Vector3.ClampMagnitude((v - prevVel[i]) / dt, 80f);
                accel[i] = Vector3.Lerp(accel[i], a, 1f - Mathf.Exp(-20f * dt));
                prevPos[i] = p;
                prevVel[i] = v;

                // a pendulum: the joint's acceleration swings the part's centre of mass the other way
                Vector3 lever = bone.rotation * (Com[i] * scale);
                Vector3 inertial = lever.sqrMagnitude > 1e-6f
                    ? bone.InverseTransformDirection(Vector3.Cross(lever, -accel[i]) / lever.sqrMagnitude) * swing
                    : Vector3.zero;

                float kp = stiff * Strength[i] * Tension(i);
                float kd = 2f * damp * Mathf.Sqrt(kp);
                Vector3 drive = inertial - animAccel * lag;
                for (int s = 0; s < steps; s++)
                {
                    omega[i] += (-kp * theta[i] - kd * omega[i] + drive) * h;
                    theta[i] += omega[i] * h;
                }
                if (theta[i].magnitude > maxRad) theta[i] = theta[i].normalized * maxRad;
                if (!float.IsFinite(theta[i].x)) { theta[i] = omega[i] = Vector3.zero; }

                float deg = theta[i].magnitude * Mathf.Rad2Deg;
                biggest = Mathf.Max(biggest, deg);
                rig.additive[i] = deg > 1e-3f ? Quaternion.AngleAxis(deg, theta[i].normalized) : Quaternion.identity;
            }
            MaxOffset = biggest;
        }

        // muscles tense to hold an attack or the skill, stay firm in a roll, go slack when hurt
        float Tension(int i)
        {
            bool swordSide = i == (int)Bone.Spine || i == (int)Bone.UpperArmR || i == (int)Bone.LowerArmR;
            if (player)
            {
                switch (player.CurrentState)
                {
                    case PlayerController.State.Skill: return 2.5f;
                    case PlayerController.State.Roll: return 1.6f;
                    case PlayerController.State.Hurt: return 0.5f;
                }
            }
            else if (bodyAnim && bodyAnim.rollProgress >= 0f) return 1.6f;   // an enemy rolling (the Mirror)
            else if (bodyAnim && bodyAnim.staggerWeight > 0.05f) return 0.5f; // an enemy staggered: slack, like hurt
            if (attacker && attacker.Busy && attacker.CurrentPhase != MeleeAttacker.Phase.Recovery)
                return swordSide ? 3f : 1.2f;
            return 1f;
        }

        void Prime(Quaternion[] target)
        {
            for (int i = 0; i < BodyRig.Count; i++)
            {
                prevTarget[i] = target[i];
                targetVel[i] = Vector3.zero;
                prevPos[i] = rig.bones[i].position;
                prevVel[i] = Vector3.zero;
                accel[i] = Vector3.zero;
            }
            primed = true;
        }

        void OnHit(HitInfo hit)
        {
            if (!simulate || hit.direction.sqrMagnitude < 1e-6f) return;
            Vector3 d = hit.direction.normalized;
            float w = 1f;
            for (int b = (int)hit.bone; b > 0; b = BodyRig.Parent[b])   // the struck part, then up to the hips
            {
                Kick(b, hit.point, d, hitStrength * hit.impact * w);
                w *= chainFalloff;
            }
            if (hit.bone == Bone.Spine || hit.bone == Bone.Hips)            // whiplash: the head lags behind
                Kick((int)Bone.Head, hit.point, d, -0.5f * hitStrength * hit.impact);
        }

        void Kick(int i, Vector3 point, Vector3 dir, float impulse)
        {
            Transform joint = rig.bones[i];
            Vector3 r = point - joint.position;
            if (r.sqrMagnitude < 1e-4f) r = -joint.up;
            omega[i] += joint.InverseTransformDirection(Vector3.Cross(r.normalized, dir)) * impulse;
        }

        public void Clear()
        {
            for (int i = 0; i < BodyRig.Count; i++)
            {
                theta[i] = omega[i] = Vector3.zero;
                rig.additive[i] = Quaternion.identity;
            }
            primed = false;
        }
    }
}

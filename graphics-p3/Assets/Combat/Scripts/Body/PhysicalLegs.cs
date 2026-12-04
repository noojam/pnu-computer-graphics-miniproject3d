// Physically driven walking for the primitive body. The character controller still decides where
// the player goes; the legs have to carry the body there:
//
//   feet     each foot is planted on the ground and does not move until it steps. A foot steps when
//            it has fallen too far from where it should be ("home": under its hip, led by the
//            body's velocity - capture-point style, so the body steps where it is moving / falling).
//            Feet alternate; at a run the next step may start before the last one lands (flight).
//            A step lifts the foot along an arc and re-aims at the latest home until it lands.
//   pelvis   a spring-mass riding on the legs: it can never be higher than the planted legs reach
//            (so the hips drop when the feet are far apart - the inverted-pendulum bob), it shifts
//            over the standing foot, sways against accelerations, and dips when a foot lands.
//   legs     two-bone IK (law of cosines) from each hip to its foot, knees bending forward.
//   strength one number for the leg muscles: support stiffness and damping, how much the body
//            sags, how deep a landing dips, and step speed. Weak legs: low, bouncy, slow steps.
//
// Runs right after the animation pose is written (BodyRig.AfterApply), so the IK has the last word
// on the legs, and hands its step rhythm back to the animator so the arms swing with the steps.
// Releases all foot plants in the air. Also blends out for rolls and death.
using UnityEngine;

namespace Combat
{
    [RequireComponent(typeof(BodyRig))]
    public class PhysicalLegs : MonoBehaviour
    {
        public bool simulate = true;
        [Tooltip("Leg muscles when rested (0 = barely holding up, 1 = firm); tiredness (low stamina) weakens them, see Strength")]
        [Range(0.05f, 1f)] public float legStrength = 0.6f;
        [Tooltip("Share of the strength left when out of stamina")]
        [Range(0.1f, 1f)] public float tiredStrength = 0.35f;
        ActiveRagdoll muscles;

        /// <summary>Leg strength now: the rested strength, less as the body tires (stamina runs low).</summary>
        public float Strength => legStrength * Mathf.Lerp(1f, tiredStrength, muscles ? muscles.Tired : 0f);

        [Header("Stepping")]
        public Vector2 stepTime = new(0.26f, 0.17f);      // walk, run (seconds per step)
        public Vector2 stepTrigger = new(0.16f, 0.4f);    // walk, run: distance from home that starts a step (m)
        public float maxStride = 0.48f;                   // a planted foot this far from its hip steps at once
        public float stepHeight = 0.12f;
        public float captureLead = 0.3f;                  // sqrt(h/g) for a 0.9 m pendulum

        [Header("Pelvis spring-mass")]
        public float weightShift = 0.35f;                 // share of the way over the standing foot
        public float swayInertia = 0.012f;                // m of lean per m/s^2 of acceleration
        public float landingDip = 0.5f;
        public float maxOffset = 0.25f;

        BodyRig rig;
        BodyAnimator anim;
        Health health;
        PlayerController player;
        /// <summary>For a driver that is not the player: false while in the air (the legs let go).</summary>
        public System.Func<bool> grounded;

        class Foot
        {
            public Bone thigh, shin;
            public float side;
            public Vector3 planted, current, from, to;
            public bool stepping;
            public float t, dur, landedAt = -9f;
        }

        Foot left, right;
        Vector3 pelvisOff, pelvisVel, lastRoot, rootVel, rootAcc;
        float weight, phase;
        bool primed;

        public float Weight => weight;
        /// <summary>The root was moved somewhere else at once: plant the feet again where they are.</summary>
        public void Snap() => primed = false;
        public int Steps { get; private set; }
        /// <summary>Largest gap this frame between a planted foot's target and where the IK leg actually
        /// put the ankle (m): 0 = the feet really stand where they were planted.</summary>
        public float ReachError { get; private set; }
        public Vector3 PelvisOffset => pelvisOff;

        void Awake()
        {
            rig = GetComponent<BodyRig>();
            anim = GetComponent<BodyAnimator>();
            health = GetComponent<Health>();
            player = GetComponent<PlayerController>();
            muscles = GetComponent<ActiveRagdoll>();
            left = new Foot { thigh = Bone.ThighL, shin = Bone.ShinL, side = -1f };
            right = new Foot { thigh = Bone.ThighR, shin = Bone.ShinR, side = 1f };
            rig.AfterApply += AfterPose;
        }

        void OnDestroy()
        {
            if (rig) rig.AfterApply -= AfterPose;
        }

        void AfterPose(float dt)
        {
            if (dt <= 0f) return;
            float legStrength = Strength;   // weaker when tired
            dt = Mathf.Min(dt, 1f / 20f);   // a long frame (hitch) must not throw the springs
            bool rolling = anim && anim.rollProgress >= 0f;
            bool want = simulate && !(health && health.IsDead) && !rolling;
            weight = Mathf.MoveTowards(weight, want ? 1f : 0f, dt * (want ? 5f : 12f));
            if ((player && !player.IsGrounded) || (grounded != null && !grounded())) weight = 0f;
            if (weight <= 0f)
            {
                primed = false;
                pelvisOff = pelvisVel = Vector3.zero;
                ReachError = 0f;
                if (anim) anim.externalPhase = float.NaN;
                return;
            }

            float s = rig.Scale;
            float l1 = 0.42f * s, l2 = 0.42f * s, ankle = 0.07f * s;
            if (!primed) Prime(l2, ankle);

            // ---- how is the body moving?
            Vector3 rp = transform.position;
            Vector3 v = (rp - lastRoot) / dt;
            v.y = 0f;
            if ((rp - lastRoot).sqrMagnitude > 4f) v = rootVel;                        // teleported
            rootAcc = Vector3.Lerp(rootAcc, Vector3.ClampMagnitude((v - rootVel) / dt, 40f), 1f - Mathf.Exp(-15f * dt));
            rootVel = v;
            lastRoot = rp;
            float speed = v.magnitude;
            float run = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(2.5f * s, 6f * s, speed));
            Vector3 fwd = Flat(transform.forward), rightDir = Flat(transform.right);

            // ---- pelvis: spring-mass that can never rise above what the planted legs reach
            Transform hips = rig[Bone.Hips];
            float drop = 0f;
            foreach (var f in new[] { left, right })
            {
                if (f.stepping) continue;
                Vector3 hip = rig[f.thigh].position;                                    // animated hip joint (before the offset)
                float d = Flat(hip - f.planted).magnitude;
                float reach = Mathf.Sqrt(Mathf.Max(0f, Sq(0.985f * (l1 + l2)) - d * d)) + ankle;
                drop = Mathf.Max(drop, (hip.y - f.planted.y) - reach);
            }
            float sag = (1f - legStrength) * 0.09f * s + run * 0.02f * s;
            Vector3 target = new(0f, -drop - sag, 0f);
            Foot standing = left.stepping && !right.stepping ? right : right.stepping && !left.stepping ? left : null;
            Vector3 hipCentre = (rig[left.thigh].position + rig[right.thigh].position) * 0.5f;
            if (standing != null) target += Vector3.Project(standing.planted - hipCentre, rightDir) * weightShift;
            target += Vector3.ClampMagnitude(-rootAcc * swayInertia, 0.12f);

            float kH = Mathf.Lerp(60f, 220f, legStrength), kV = Mathf.Lerp(90f, 520f, legStrength);
            float zV = Mathf.Lerp(0.3f, 0.8f, legStrength);
            Vector3 err = target - pelvisOff;
            Vector3 accel = new(err.x * kH, err.y * kV, err.z * kH);
            accel -= new Vector3(2f * 0.7f * Mathf.Sqrt(kH) * pelvisVel.x, 2f * zV * Mathf.Sqrt(kV) * pelvisVel.y, 2f * 0.7f * Mathf.Sqrt(kH) * pelvisVel.z);
            pelvisVel += accel * dt;
            pelvisOff += pelvisVel * dt;
            if (pelvisOff.y > -drop + 0.01f) { pelvisOff.y = -drop + 0.01f; pelvisVel.y = Mathf.Min(pelvisVel.y, 0f); }   // legs are not longer than they are
            pelvisOff = Vector3.ClampMagnitude(pelvisOff, maxOffset * s);
            hips.position += pelvisOff * weight;                                       // thighs and the upper body ride along

            // ---- feet: step when a planted foot has fallen behind where it should be
            float stepDur = Mathf.Lerp(stepTime.x, stepTime.y, run) * Mathf.Lerp(1.15f, 0.92f, legStrength);
            float trigger = Mathf.Lerp(stepTrigger.x, stepTrigger.y, run) * s;
            Vector3 lead = v * (stepDur * 0.55f) + Flat(pelvisVel) * captureLead;
            Vector3 homeL = Home(left, rightDir, lead), homeR = Home(right, rightDir, lead);
            float needL = left.stepping ? 0f : Flat(left.planted - homeL).magnitude;
            float needR = right.stepping ? 0f : Flat(right.planted - homeR).magnitude;
            TryStep(left, right, homeL, needL, needR, Behind(left), trigger, stepDur, run, s);
            TryStep(right, left, homeR, needR, needL, Behind(right), trigger, stepDur, run, s);

            foreach (var (f, home) in new[] { (left, homeL), (right, homeR) })
            {
                if (f.stepping)
                {
                    f.to = Vector3.Lerp(f.to, home, 1f - Mathf.Exp(-12f * dt));      // re-aim while in the air
                    f.t += dt / f.dur;
                    float u = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(f.t));
                    Vector3 p = Vector3.Lerp(f.from, f.to, u);
                    p.y = Ground(p) + Mathf.Sin(Mathf.PI * Mathf.Clamp01(f.t)) * stepHeight * s * (1f + 0.6f * run);
                    f.current = p;
                    if (f.t >= 1f) Land(f, speed, run);
                }
                else
                {
                    // never leave a planted foot further behind than the leg reaches (long frames,
                    // knockbacks): it is dragged along and steps on the next frame
                    Vector3 hipFlat = rig[f.thigh].position;
                    Vector3 off = Flat(f.planted - hipFlat);
                    float hard = (maxStride + 0.14f) * s;
                    if (off.magnitude > hard)
                    {
                        Vector3 p = hipFlat + off.normalized * hard;
                        f.planted = new Vector3(p.x, Ground(p), p.z);
                    }
                    f.current = f.planted;
                }
            }

            // ---- legs: two-bone IK from each hip to its foot
            Vector3 pole = fwd;
            SolveLeg(left, pole - rightDir * 0.15f, l1, l2, ankle);
            SolveLeg(right, pole + rightDir * 0.15f, l1, l2, ankle);
            float error = 0f;
            foreach (var f in new[] { left, right })
            {
                if (f.stepping) continue;
                Transform shin = rig[f.shin];
                Vector3 ankleAt = shin.position + shin.rotation * (Vector3.down * l2);
                error = Mathf.Max(error, (ankleAt - (f.planted + Vector3.up * ankle)).magnitude);
            }
            ReachError = error * weight;

            // ---- arms swing with the real steps
            if (left.stepping) phase = -Mathf.PI * 0.5f + Mathf.PI * Mathf.Clamp01(left.t);
            else if (right.stepping) phase = Mathf.PI * 0.5f + Mathf.PI * Mathf.Clamp01(right.t);
            if (anim) anim.externalPhase = weight > 0.5f ? phase : float.NaN;
        }

        Vector3 Home(Foot f, Vector3 rightDir, Vector3 lead)
        {
            Vector3 p = rig[f.thigh].position + rightDir * (f.side * 0.03f * rig.Scale) + lead;
            p.y = Ground(p);
            return p;
        }

        // horizontal distance from a planted foot to the point under its hip (how stretched the leg is)
        float Behind(Foot f) => f.stepping ? 0f : Flat(f.planted - rig[f.thigh].position).magnitude;

        void TryStep(Foot f, Foot other, Vector3 home, float need, float otherNeed, float stretch, float trigger, float dur, float run, float s)
        {
            if (f.stepping || Time.time - f.landedAt < 0.05f) return;
            bool forced = stretch > maxStride * s;                              // the leg cannot reach any further
            bool otherBusy = other.stepping && other.t < Mathf.Lerp(0.95f, 0.5f, run);
            if (!forced && (need < trigger || otherBusy)) return;
            if (!forced && !other.stepping && otherNeed > need) return;        // the foot further behind goes first
            f.stepping = true;
            f.t = 0f;
            f.from = f.current;
            f.to = home;
            f.dur = dur * Mathf.Clamp(need / (trigger * 1.6f), 0.6f, 1f);     // small corrections are quicker
        }

        void Land(Foot f, float speed, float run)
        {
            f.stepping = false;
            f.t = 1f;
            f.planted = f.current = new Vector3(f.to.x, Ground(f.to), f.to.z);
            f.landedAt = Time.time;
            Steps++;
            pelvisVel.y -= landingDip * (0.3f + 0.25f * speed) * (1.3f - Strength);   // the leg takes the weight
            if (player && CombatFx.I)
            {
                CombatFx.I.Play(ProceduralSfx.RandomStep, Mathf.Lerp(0.05f, 0.12f, run), Random.Range(0.94f, 1.06f));   // soft and quiet: heard all the time
                if (run > 0.5f) CombatFx.I.Dust(f.planted, 1, 0.35f);
            }
        }

        void SolveLeg(Foot f, Vector3 pole, float l1, float l2, float ankle)
        {
            Transform thigh = rig[f.thigh], shin = rig[f.shin];
            Vector3 a = thigh.position;
            Vector3 target = f.current + Vector3.up * ankle;
            Vector3 af = target - a;
            float d = Mathf.Clamp(af.magnitude, Mathf.Abs(l1 - l2) + 1e-3f, (l1 + l2) * 0.999f);
            Vector3 dir = af.sqrMagnitude > 1e-8f ? af.normalized : Vector3.down;
            float cosA = Mathf.Clamp((l1 * l1 + d * d - l2 * l2) / (2f * l1 * d), -1f, 1f);
            float ang = Mathf.Acos(cosA);
            Vector3 bend = Vector3.ProjectOnPlane(pole, dir);
            bend = bend.sqrMagnitude > 1e-6f ? bend.normalized : Vector3.Cross(dir, Vector3.right).normalized;
            Vector3 knee = a + (dir * Mathf.Cos(ang) + bend * Mathf.Sin(ang)) * l1;
            Vector3 foot = a + dir * d;

            thigh.rotation = Quaternion.Slerp(thigh.rotation, BoneRotation(knee - a, pole), weight);
            shin.rotation = Quaternion.Slerp(shin.rotation, BoneRotation(foot - knee, pole), weight);
        }

        // a limb whose local -Y runs along `along`, with its local +Z (toes) turned towards `forward`
        static Quaternion BoneRotation(Vector3 along, Vector3 forward)
        {
            Vector3 y = -along.normalized;
            Vector3 z = Vector3.ProjectOnPlane(forward, y);
            if (z.sqrMagnitude < 1e-6f) z = Vector3.ProjectOnPlane(Vector3.forward, y);
            return Quaternion.LookRotation(z.normalized, y);
        }

        void Prime(float l2, float ankle)
        {
            foreach (var f in new[] { left, right })
            {
                Transform shin = rig[f.shin];
                Vector3 p = shin.position + shin.rotation * (Vector3.down * l2);
                p.y = Ground(p);
                f.planted = f.current = f.from = f.to = p;
                f.stepping = false;
                f.t = 1f;
            }
            lastRoot = transform.position;
            rootVel = rootAcc = Vector3.zero;
            pelvisOff = pelvisVel = Vector3.zero;
            primed = true;
        }

        float Ground(Vector3 p)
        {
            return Physics.Raycast(p + Vector3.up * 1.5f, Vector3.down, out var hit, 4f, Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)
                ? hit.point.y : transform.position.y;
        }

        static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v;
        }

        static float Sq(float x) => x * x;
    }
}

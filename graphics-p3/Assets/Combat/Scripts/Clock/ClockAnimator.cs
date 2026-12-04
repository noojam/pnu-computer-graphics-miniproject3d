// Procedural animation for the Deadline Clock.
//
//   time     the face tells the time: it starts at 11:55:00 and runs on in real time (twice as fast
//            once overdue). The second hand ticks once a second, and the tick can be heard near it.
//   waddle   walking rocks the whole body from foot to foot (a roll about the foot it stands on),
//            with a small hop and the free leg swinging forward
//   attacks  windup blends to the attack's raised ClockPose (and holds it), the active phase goes
//            raised -> follow, recovery holds the follow pose for recoveryHold, then blends back.
//            The hands blend from telling the time to the pose's angles, and grow into blades.
//   tipping  pitch turns about the front edge of the feet (forward) or the back edge (backward), so
//            Time's Up falls flat on its face and death topples it onto its back
//   bells    the hammer rattles between the bells and the body shakes; the bell sound repeats
//   flinch   a damped spring on the body, kicked by each hit
//   stagger  leans back dazed, hands spinning; death: on its back, hands drooping, feet up
//   presence 0..1 scales the whole clock (it shrinks away to nothing for a time skip)
using UnityEngine;

namespace Combat
{
    [RequireComponent(typeof(ClockRig))]
    public class ClockAnimator : MonoBehaviour
    {
        [Header("Clock face")]
        [Tooltip("Time shown when the scene starts, in seconds after midnight (11:55:00)")]
        public float startTime = 11f * 3600f + 55f * 60f;
        [Tooltip("Overdue: the clock runs twice as fast and the face burns red")]
        public bool overdue;
        [ColorUsage(false, true)] public Color overdueFace = new(1.6f, 0.25f, 0.18f);
        [Tooltip("The ticking can be heard within this distance (m)")]
        public float tickRange = 18f;

        [Header("Time skip")]
        [Range(0f, 1f)] public float presence = 1f;

        [Header("Walk")]
        public float stride = 1.3f;   // metres per step

        [Header("Flinch spring")]
        public float flinchStiffness = 80f;
        [Range(0.05f, 1.5f)] public float flinchDamping = 0.35f;
        public float bodyFlinch = 0.35f;

        static readonly ClockPose StaggerPose = new() { pitch = -14f, roll = 10f, lift = -0.05f, bells = 0.45f };
        static readonly ClockPose DeadPose = new() { pitch = -82f, lift = -0.32f, hands = 1f, minute = 172f, hour = 196f };
        static readonly Vector3 FrontEdge = new(0f, -ClockBody.PivotHeight, 0.55f);
        static readonly Vector3 BackEdge = new(0f, -ClockBody.PivotHeight, -0.5f);
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        ClockRig rig;
        MeleeAttacker attacker;
        Health health;
        AI.EnemyBrain brain;
        Material faceMat;
        Color faceBase;
        Vector3 lastPos;
        float speed, move, phase, deadBlend, overdueK, dizzy, clockTime;
        int lastSecond = -1;
        float nextBell;
        ClockPose action, from;
        int seenAttack = -1;
        Vector3 theta, omega;
        Quaternion bellLRest, bellRRest;

        /// <summary>Seconds after midnight shown on the face.</summary>
        public float ClockTime => clockTime;

        void Start()
        {
            rig = GetComponent<ClockRig>();
            attacker = GetComponent<MeleeAttacker>();
            health = GetComponent<Health>();
            brain = GetComponent<AI.EnemyBrain>();
            lastPos = transform.position;
            clockTime = startTime;
            if (health) { health.Hit += OnHit; health.Revived += () => clockTime = startTime; }
            if (rig.face)
            {
                faceMat = rig.face.material;   // an instance: HitFlashBody uses property blocks on top
                faceBase = faceMat.HasProperty(BaseColor) ? faceMat.GetColor(BaseColor) : Color.white;
            }
            bellLRest = rig.bellL.localRotation;
            bellRRest = rig.bellR.localRotation;
        }

        void OnDestroy()
        {
            if (faceMat) Destroy(faceMat);
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f || rig == null) return;
            float t = Time.time;
            bool dead = health && health.IsDead;

            // ---- how fast is the root moving?
            Vector3 v = (transform.position - lastPos) / dt;
            lastPos = transform.position;
            v.y = 0f;
            speed = Mathf.Lerp(speed, v.magnitude, 1f - Mathf.Exp(-10f * dt));
            move = Mathf.MoveTowards(move, Mathf.Clamp01(speed / 0.8f), dt * 4f);
            phase = Mathf.Repeat(phase + speed * dt / stride * Mathf.PI, 2f * Mathf.PI);   // one step = half a cycle

            // ---- action pose: attack, or settle back to standing
            if (attacker && attacker.Busy && attacker.Current is ClockAttackData a)
            {
                float u = attacker.PhaseProgress;
                if (attacker.AttackId != seenAttack) { seenAttack = attacker.AttackId; from = action; }
                switch (attacker.CurrentPhase)
                {
                    case MeleeAttacker.Phase.Windup:
                        action = ClockPose.Lerp(from, a.clockRaised, Mathf.SmoothStep(0f, 1f, u / a.raiseTime));
                        break;
                    case MeleeAttacker.Phase.Active:
                        action = ClockPose.Lerp(a.clockRaised, a.clockFollow, Mathf.SmoothStep(0f, 1f, u));
                        break;
                    default:
                        var rest = new ClockPose   // don't unwind a full spin (of the body or the hands)
                        {
                            spin = Mathf.Round(a.clockFollow.spin / 360f) * 360f,
                            minute = Mathf.Round(a.clockFollow.minute / 360f) * 360f,
                            hour = Mathf.Round(a.clockFollow.hour / 360f) * 360f,
                        };
                        float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a.recoveryHold, 1f, u));
                        action = ClockPose.Lerp(a.clockFollow, rest, k);
                        break;
                }
            }
            else
            {
                action.spin -= Mathf.Round(action.spin / 360f) * 360f;   // a full turn looks the same as none
                action = ClockPose.Lerp(action, default, 1f - Mathf.Exp(-6f * dt));
            }

            // ---- stagger and death on top
            float sw = brain ? brain.StaggerWeight : 0f;
            var pose = ClockPose.Lerp(action, StaggerPose, sw);
            deadBlend = Mathf.MoveTowards(deadBlend, dead ? 1f : 0f, dt / 0.8f);
            float fall = deadBlend * deadBlend;   // topples: slow start, fast finish
            pose = ClockPose.Lerp(pose, DeadPose, fall);

            // ---- the time on the face
            overdueK = Mathf.MoveTowards(overdueK, overdue && !dead ? 1f : 0f, dt * 1.5f);
            if (!dead) clockTime += dt * (overdue ? 2f : 1f);
            dizzy += dt * 900f * sw;
            int second = Mathf.FloorToInt(clockTime);
            if (second != lastSecond)
            {
                if (lastSecond >= 0 && !dead) Tick();
                lastSecond = second;
            }

            // ---- flinch spring
            Spring(ref theta, ref omega, dt, 12f);

            // ---- bells: hammer, shaking, the ring repeating
            if (pose.bells > 0.55f && t >= nextBell && !dead)
            {
                nextBell = t + 0.85f;
                if (CombatFx.I) CombatFx.I.Play(ProceduralSfx.Bell, 0.7f * pose.bells, overdue ? 1.12f : 1f);
            }

            Compose(pose, t, fall);
        }

        void Compose(in ClockPose p, float t, float dead)
        {
            float sinP = Mathf.Sin(phase);
            float waddle = 9f * move * sinP * (1f - dead);
            float roll = p.roll + waddle;
            float hop = 0.06f * move * Mathf.Abs(Mathf.Cos(phase)) * (1f - dead);
            Vector3 shake = p.bells * 0.035f * new Vector3(Mathf.Sin(t * 91f), Mathf.Sin(t * 77f + 1f), 0f);

            // pivot: tip over the front / back edge of the feet, rock over the foot it leans on
            float pitchW = Mathf.Clamp01(Mathf.Abs(p.pitch) / 15f);
            float rollW = Mathf.Clamp01(Mathf.Abs(roll) / 6f);
            Vector3 edge = p.pitch >= 0f ? FrontEdge : BackEdge;
            Vector3 c = new(Mathf.Sign(roll) * 0.72f * rollW, -ClockBody.PivotHeight * Mathf.Max(pitchW, rollW), edge.z * pitchW);

            float vanish = 1f - presence;
            Quaternion yaw = Quaternion.AngleAxis(p.yaw + p.spin + vanish * 540f, Vector3.up);
            Quaternion rot = yaw * Quaternion.AngleAxis(p.pitch, Vector3.right) * Quaternion.AngleAxis(-roll, Vector3.forward) * Rot(theta);
            float s = Mathf.Max(0.001f, presence);
            rig.body.localRotation = rot;
            rig.body.localPosition = rig.bodyRest * s + (yaw * c - rot * c) * s + Vector3.up * ((p.lift + hop) * s) + Vector3.right * (p.side * s) + shake;
            rig.body.localScale = Vector3.one * s;

            // hands: the time, or the pose's angles; grown into blades
            float tm = clockTime;
            float secA = Mathf.Floor(tm) % 60f * 6f;
            float minA = (tm / 60f % 60f) * 6f + dizzy;
            float hourA = (tm / 3600f % 12f) * 30f + dizzy / 12f;
            rig.minuteHand.localRotation = Quaternion.AngleAxis(Mathf.LerpAngle(minA, p.minute, p.hands), Vector3.forward);
            rig.hourHand.localRotation = Quaternion.AngleAxis(Mathf.LerpAngle(hourA, p.hour, p.hands), Vector3.forward);
            rig.secondHand.localRotation = Quaternion.AngleAxis(secA, Vector3.forward);
            rig.minuteHand.localScale = new Vector3(1f, 1f + p.minuteGrow, 1f);
            rig.hourHand.localScale = new Vector3(1f, 1f + p.hourGrow, 1f);

            // bells and hammer
            float ring = Mathf.Sin(t * 2f * Mathf.PI * 22f);
            rig.hammer.localRotation = Quaternion.AngleAxis(ring * 28f * p.bells, Vector3.forward);
            rig.bellL.localRotation = bellLRest * Quaternion.AngleAxis(Mathf.Sin(t * 70f) * 5f * p.bells, Vector3.forward);
            rig.bellR.localRotation = bellRRest * Quaternion.AngleAxis(Mathf.Sin(t * 70f + 2f) * 5f * p.bells, Vector3.forward);

            // legs: the free leg swings forward; dead, both feet stick up
            float swing = 22f * move * (1f - dead);
            float kick = 55f * dead;
            rig.legL.localRotation = Quaternion.AngleAxis(-(Mathf.Max(0f, sinP) * swing + kick), Vector3.right);
            rig.legR.localRotation = Quaternion.AngleAxis(-(Mathf.Max(0f, -sinP) * swing + kick), Vector3.right);

            // overdue: the face burns red
            if (faceMat) faceMat.SetColor(BaseColor, Color.Lerp(faceBase, overdueFace, overdueK * (0.75f + 0.25f * Mathf.Sin(t * 6f))));
        }

        void Tick()
        {
            if (!CombatFx.I || !brain || !brain.Player || presence < 0.5f) return;
            float d = Vector3.Distance(brain.Player.transform.position, transform.position);
            float vol = Mathf.Clamp01(1f - d / tickRange);
            if (vol > 0.01f) CombatFx.I.Play(ProceduralSfx.Tick, 0.45f * vol, overdue ? 1.25f : 1f);
        }

        void OnHit(HitInfo hit)
        {
            if (rig == null || hit.direction.sqrMagnitude < 1e-6f) return;
            Vector3 d = hit.direction.normalized;
            Vector3 r = hit.point - rig.body.position;
            if (r.sqrMagnitude > 1e-4f)
                omega += rig.body.InverseTransformDirection(Vector3.Cross(r.normalized, d)) * (bodyFlinch * hit.impact);
        }

        // damped angular spring on a rotation vector (semi-implicit Euler), clamped
        void Spring(ref Vector3 th, ref Vector3 om, float dt, float maxDeg)
        {
            float k = flinchStiffness, c = 2f * flinchDamping * Mathf.Sqrt(k);
            om += (-k * th - c * om) * dt;
            th += om * dt;
            float max = maxDeg * Mathf.Deg2Rad;
            if (th.magnitude > max) th = th.normalized * max;
        }

        static Quaternion Rot(Vector3 th)
        {
            float a = th.magnitude;
            return a > 1e-5f ? Quaternion.AngleAxis(a * Mathf.Rad2Deg, th / a) : Quaternion.identity;
        }
    }
}

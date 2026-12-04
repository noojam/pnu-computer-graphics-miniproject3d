// Runs one melee attack at a time (windup -> active -> recovery) and does the hit test while its
// hitboxes are live. Shared by the player, the Knight and the monster; the owner starts attacks
// and calls Tick().
//
// Hitboxes: capsules attached to transforms (a sword blade, jaws, claws, a tail, a ground
// shockwave). Each attack names the ones it uses with a bit mask.
//
// Hit test, every frame a hitbox is live (after the body was posed, execution order 50):
//   between the previous and this frame the capsule sweeps an area; we cut that motion into
//   sub-steps no longer than its radius and test each intermediate capsule against every hurt
//   capsule, so a fast swing cannot pass through a body between two frames.
//   Each body is hit at most once per attack.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Combat
{
    [Serializable]
    public class Hitbox
    {
        public string name = "Blade";
        public Transform bone;
        public Vector3 a, b;          // segment ends in bone space (a == b: sphere)
        public float radius = 0.06f;  // in bone space (scales with the body)

        public Hitbox() { }
        public Hitbox(string name, Transform bone, Vector3 a, Vector3 b, float radius)
        {
            this.name = name; this.bone = bone; this.a = a; this.b = b; this.radius = radius;
        }
    }

    [DefaultExecutionOrder(50)]
    public class MeleeAttacker : MonoBehaviour
    {
        public enum Phase { None, Windup, Active, Recovery }

        public struct TrailSample { public Vector3 a, b; public float time; }

        public static readonly List<MeleeAttacker> All = new();

        public Hitbox[] hitboxes = Array.Empty<Hitbox>();
        [Tooltip("Plays every attack faster (>1) or slower (<1): windup, swing, recovery and step alike")]
        public float speed = 1f;

        public AttackData Current { get; private set; }
        public Phase CurrentPhase { get; private set; }
        public float PhaseTime { get; private set; }
        public int AttackId { get; private set; }
        public bool Busy => CurrentPhase != Phase.None;
        public bool CanCancel => CurrentPhase == Phase.None || (CurrentPhase == Phase.Recovery && PhaseTime >= Current.cancelAfter);
        public float PhaseProgress
        {
            get
            {
                float len = Length(CurrentPhase);
                return len > 0f ? Mathf.Clamp01(PhaseTime / len) : 1f;
            }
        }

        /// <summary>Metres this attack steps forward (can be aimed before the step starts).</summary>
        public float LungeDistance { get; private set; }
        /// <summary>Where a leap lands; set by the owner while aiming.</summary>
        public Vector3 TargetPoint { get; set; }
        /// <summary>Attacker root pose for the ground warning: follows during the windup, then freezes.</summary>
        public Pose TelegraphPose { get; private set; }

        public event Action<Health, HitInfo> Landed;

        /// <summary>Any attacker landed a hit / had one dodged / started a live swing (effects, sound).</summary>
        public static event Action<MeleeAttacker, Health, HitInfo> AnyLanded;
        public static event Action<MeleeAttacker, Health, HitInfo> AnyDodged;
        public static event Action<MeleeAttacker> AnySwing;

        Health self;
        AttackData swing;            // attack whose active frames are being tested
        float elapsed;
        bool activeThisFrame;
        Vector3[] prevA, prevB;
        bool[] havePrev;
        List<TrailSample>[] trails;
        readonly HashSet<Health> hitThisSwing = new();
        readonly HashSet<Health> dodgedThisSwing = new();

        bool? enemySide;
        bool EnemySide => enemySide ??= GetComponent<IEnemySide>() != null;

        void Awake()
        {
            self = GetComponent<Health>();
            EnsureState();
        }

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        void EnsureState()
        {
            int n = hitboxes.Length;
            if (prevA != null && prevA.Length == n) return;
            prevA = new Vector3[n];
            prevB = new Vector3[n];
            havePrev = new bool[n];
            trails = new List<TrailSample>[n];
            for (int i = 0; i < n; i++) trails[i] = new List<TrailSample>();
        }

        public List<TrailSample> Trail(int i) => trails[i];

        public void Begin(AttackData attack)
        {
            Current = swing = attack;
            CurrentPhase = Phase.Windup;
            PhaseTime = elapsed = 0f;
            AttackId++;
            LungeDistance = attack.lunge;
            TelegraphPose = new Pose(transform.position, transform.rotation);
            TargetPoint = transform.position + transform.forward * attack.lunge;
            hitThisSwing.Clear();
            dodgedThisSwing.Clear();
        }

        public void Cancel()
        {
            Current = null;
            CurrentPhase = Phase.None;
        }

        /// <summary>Change how far this attack steps, allowed until the step begins.</summary>
        public bool SetLunge(float metres)
        {
            if (Current == null || CurrentPhase != Phase.Windup || PhaseTime >= Current.windup * Current.lungeFrom) return false;
            LungeDistance = metres;
            return true;
        }

        /// <summary>Is hitbox i part of the attack being played?</summary>
        public bool Uses(int i) => Current != null && (Current.hitboxMask & (1 << i)) != 0;

        /// <summary>Advance the attack. Returns metres to step forward this frame (lunge).</summary>
        public float Tick(float dt)
        {
            if (!Busy) return 0f;
            dt *= speed;
            var a = Current;
            float before = Lunge(a, elapsed);
            elapsed += dt;
            PhaseTime += dt;
            while (CurrentPhase != Phase.None && PhaseTime >= Length(CurrentPhase))
            {
                PhaseTime -= Length(CurrentPhase);
                CurrentPhase = CurrentPhase switch
                {
                    Phase.Windup => Phase.Active,
                    Phase.Active => Phase.Recovery,
                    _ => Phase.None,
                };
                if (CurrentPhase == Phase.Recovery) activeThisFrame = true;   // even if a long frame skips past it
                if (CurrentPhase == Phase.Active && a.hitboxMask != 0) AnySwing?.Invoke(this);
            }
            if (CurrentPhase == Phase.None) Current = null;
            return Lunge(a, elapsed) - before;
        }

        float Length(Phase p) => Current == null ? 0f : p switch
        {
            Phase.Windup => Current.windup,
            Phase.Active => Current.active,
            Phase.Recovery => Current.recovery,
            _ => 0f,
        };

        // forward step: eased from lungeFrom x windup to the end of the active phase
        float Lunge(AttackData a, float t)
        {
            float u = Mathf.InverseLerp(a.windup * a.lungeFrom, a.windup + a.active, t);
            return LungeDistance * Mathf.SmoothStep(0f, 1f, u);
        }

        public void HitboxWorld(int i, out Vector3 a, out Vector3 b, out float r)
        {
            var h = hitboxes[i];
            a = h.bone.TransformPoint(h.a);
            b = h.bone.TransformPoint(h.b);
            r = h.radius * h.bone.lossyScale.x;
        }

        void LateUpdate()
        {
            EnsureState();
            if (CurrentPhase == Phase.Windup) TelegraphPose = new Pose(transform.position, transform.rotation);

            // live: inside the active phase after liveFrom, or a frame that skipped over it
            bool live = swing != null &&
                        ((CurrentPhase == Phase.Active && PhaseTime >= swing.active * swing.liveFrom) || activeThisFrame);
            activeThisFrame = false;

            for (int i = 0; i < hitboxes.Length; i++)
            {
                if (!hitboxes[i].bone) continue;
                HitboxWorld(i, out var a1, out var b1, out float r);
                if (live && (swing.hitboxMask & (1 << i)) != 0)
                {
                    if (!havePrev[i]) { prevA[i] = a1; prevB[i] = b1; }
                    Sweep(prevA[i], prevB[i], a1, b1, r, i);
                    trails[i].Add(new TrailSample { a = a1, b = b1, time = Time.time });
                }
                prevA[i] = a1;
                prevB[i] = b1;
                havePrev[i] = true;
                var tr = trails[i];
                while (tr.Count > 0 && Time.time - tr[0].time > 0.5f) tr.RemoveAt(0);
            }
        }

        void Sweep(Vector3 a0, Vector3 b0, Vector3 a1, Vector3 b1, float r, int box)
        {
            float travel = Mathf.Max((b1 - b0).magnitude, (a1 - a0).magnitude);
            int steps = Mathf.Clamp(Mathf.CeilToInt(travel / Mathf.Max(0.02f, r)), 1, 16);
            Vector3 mid = (a0 + b0 + a1 + b1) * 0.25f;
            float spread = travel + (b1 - a1).magnitude;   // generous radius of the swept area around mid
            Vector3 motion = (b1 - b0) + (a1 - a0);
            bool still = motion.sqrMagnitude < 1e-4f;      // a shockwave: push away from the attacker instead

            for (int k = Hurtboxes.All.Count - 1; k >= 0; k--)
            {
                var body = Hurtboxes.All[k];
                var hp = body.Health;
                if (!hp || hp == self || hp.IsDead || hitThisSwing.Contains(hp)) continue;
                if (EnemySide && body.EnemySide) continue;   // bosses and their copies don't hit each other
                if ((body.BoundCenter - mid).magnitude > body.BoundRadius + spread + r) continue;   // broad phase

                for (int i = 1; i <= steps; i++)
                {
                    float s = i / (float)steps;
                    if (!body.Test(Vector3.Lerp(a0, a1, s), Vector3.Lerp(b0, b1, s), r, out var point, out var bone, out var label)) continue;
                    Vector3 dir = still ? Flat(point - transform.position) : motion.normalized;
                    Resolve(hp, new HitInfo
                    {
                        attacker = this, damage = swing.damage, impact = swing.impact,
                        point = point, direction = dir, bone = bone, partName = label,
                    }, hitboxes[box].name);
                    break;
                }
            }
        }

        static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward;
        }

        /// <summary>A hit that does not come from a swing (a delayed bomb, a ground wave): goes through
        /// the same path as a swing's hit (i-frames, log, hit-stop, effects). True if it landed.</summary>
        public bool ApplyHit(Health target, HitInfo hit, string with)
        {
            hit.attacker = this;
            if (target.TryHit(hit))
            {
                HitLog.Add(hit.point, false, $"{UiText.NameOf(this)} → {UiText.NameOf(target)}   -{hit.damage:0}");
                HitStop.OnHit(hit.impact);
                Landed?.Invoke(target, hit);
                AnyLanded?.Invoke(this, target, hit);
                return true;
            }
            HitLog.Add(hit.point, true, $"{UiText.NameOf(target)} 회피!   ({UiText.NameOf(this)}의 공격)");
            AnyDodged?.Invoke(this, target, hit);
            return false;
        }

        void Resolve(Health target, HitInfo hit, string with)
        {
            if (target.TryHit(hit))
            {
                hitThisSwing.Add(target);
                HitLog.Add(hit.point, false, $"{UiText.NameOf(this)} → {UiText.NameOf(target)}   -{hit.damage:0}");
                HitStop.OnHit(hit.impact);
                Landed?.Invoke(target, hit);
                AnyLanded?.Invoke(this, target, hit);
            }
            else if (dodgedThisSwing.Add(target))
            {
                // not added to hitThisSwing: if the i-frames end while the hitbox is still inside, it lands
                HitLog.Add(hit.point, true, $"{UiText.NameOf(target)} 회피!   ({UiText.NameOf(this)}의 공격)");
                AnyDodged?.Invoke(this, target, hit);
            }
        }
    }
}

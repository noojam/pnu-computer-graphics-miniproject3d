// A reflection of the Mirror Self that steps out of thin air (a flash of glass) for a moment:
//
//   Strike  appears at a spot round the player, plays one attack at them (with the Mirror Self's
//           own attack, so its windup is drawn on the ground too), then shatters away
//   Hunt    fights next to the Mirror Self for a while: runs in, slashes, cleaves, leaps, never
//           stops pressing, then shatters away
//
// It has no health of its own: whatever hits it is passed on to the Mirror Self (one shared bar),
// and a Space Cut that reaches it is taken in by the Mirror Self, as if it had reached the original.
// The builder makes a few of them, inactive; the Mirror Self's brain calls them up.
using UnityEngine;

namespace Combat
{
    [RequireComponent(typeof(CharacterController), typeof(Health), typeof(MeleeAttacker))]
    public class MirrorClone : MonoBehaviour, IEnemySide, ISpaceCutAbsorber
    {
        enum Mode { Off, Strike, Hunt }

        public AI.MirrorBrain owner;
        public float runSpeed = 4.6f, strafeSpeed = 2.4f, turnSpeed = 540f, trackSpeed = 240f, gravity = 20f;
        [ColorUsage(false, true)] public Color flashColor = new(1.6f, 1.2f, 2.6f);

        Mode mode;
        CharacterController cc;
        Health health;
        MeleeAttacker attacker;
        BodyAnimator anim;
        ActiveRagdoll ragdoll;
        PlayerController player;
        AttackData[] chain = System.Array.Empty<AttackData>();
        int index;
        bool started, leaping;
        float startAt, until, gap, side, verticalSpeed, stunned;

        public bool Busy => mode != Mode.Off;

        void Awake() => Init();

        // also called before the first activation (Awake has not run on an object built inactive)
        void Init()
        {
            if (cc) return;
            cc = GetComponent<CharacterController>();
            health = GetComponent<Health>();
            attacker = GetComponent<MeleeAttacker>();
            anim = GetComponent<BodyAnimator>();
            ragdoll = GetComponent<ActiveRagdoll>();
            health.maxHp = 1e6f;
            health.Revive();
            health.Hit += PassOn;
        }

        PlayerController Player => player ? player : player = FindFirstObjectByType<PlayerController>();
        Vector3 ToPlayer
        {
            get
            {
                if (!Player) return transform.forward;
                Vector3 d = Player.transform.position - transform.position;
                d.y = 0f;
                return d;
            }
        }

        // ------------------------------------------------------------------ called by the Mirror Self
        /// <summary>Appear at a point facing the player and play one attack after a delay.</summary>
        public void Strike(Vector3 at, AttackData attack, float delay)
        {
            Appear(at);
            mode = Mode.Strike;
            chain = new[] { attack };
            index = 0;
            started = false;
            startAt = Time.time + delay;
        }

        /// <summary>Appear and fight alongside the Mirror Self for a while.</summary>
        public void Hunt(Vector3 at, float duration)
        {
            Appear(at);
            mode = Mode.Hunt;
            started = false;
            until = Time.time + duration;
            gap = Random.Range(0.2f, 0.6f);
            side = Random.value < 0.5f ? -1f : 1f;
        }

        public void Vanish()
        {
            if (!gameObject.activeSelf) return;
            Init();
            Burst(transform.position + Vector3.up * 1f, 0.8f);
            attacker.Cancel();
            mode = Mode.Off;
            gameObject.SetActive(false);
        }

        void Appear(Vector3 at)
        {
            Init();
            gameObject.SetActive(false);   // moved while inactive: the animator doesn't read a run
            Vector3 face = Player ? Player.transform.position - at : -transform.forward;
            face.y = 0f;
            cc.enabled = false;
            transform.SetPositionAndRotation(at, Quaternion.LookRotation(face.sqrMagnitude > 1e-4f ? face : Vector3.forward));
            cc.enabled = true;
            verticalSpeed = 0f;
            stunned = 0f;
            leaping = false;
            gameObject.SetActive(true);
            if (ragdoll) ragdoll.Clear();
            if (anim) anim.Snap();
            Burst(at + Vector3.up * 1f, 1.2f);
        }

        void Burst(Vector3 at, float volume)
        {
            var fx = CombatFx.I;
            if (!fx) return;
            fx.Flash(at, 2.2f, flashColor);
            fx.Sparks(at, Vector3.up, 16, new Color(flashColor.r, flashColor.g, flashColor.b) * 0.6f, 5f);
            fx.Play(ProceduralSfx.Cut, 0.4f * volume, 1.6f);
        }

        // one bar: damage to a reflection goes to the Mirror Self (no stagger from far away)
        void PassOn(HitInfo hit)
        {
            if (!owner || owner.Health.IsDead) return;
            var h = hit;
            h.impact = 0f;
            owner.Health.TryHit(h);
            if (hit.impact >= 2f && mode == Mode.Hunt)   // a heavy blow knocks it out of its swing
            {
                attacker.Cancel();
                stunned = 0.6f;
            }
        }

        public bool AbsorbSpaceCut(SpaceCutSkill cut, Vector3 point)
        {
            if (!owner || !owner.AbsorbSpaceCut(cut, point)) return false;
            Vanish();
            return true;
        }

        // ------------------------------------------------------------------ behaviour
        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f || mode == Mode.Off) return;
            if (!owner || owner.Health.IsDead || !Player || Player.CurrentState == PlayerController.State.Dead ||
                transform.position.y < PlayerController.FallDeathY) { Vanish(); return; }

            Vector3 move = Vector3.zero;
            if (mode == Mode.Strike) StrikeStep(dt, ref move);
            else HuntStep(dt, ref move);
            if (mode == Mode.Off) return;

            if (cc.isGrounded && verticalSpeed < 0f) verticalSpeed = -2f;
            verticalSpeed -= gravity * dt;
            cc.Move(move + Vector3.up * (verticalSpeed * dt));
        }

        void Face(Vector3 dir, float degPerSec, float dt)
        {
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-6f) return;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), degPerSec * dt);
        }

        void StrikeStep(float dt, ref Vector3 move)
        {
            if (!started)
            {
                Face(ToPlayer, turnSpeed, dt);
                if (Time.time < startAt) return;
                started = true;
                attacker.Begin(chain[0]);
            }
            if (!Swing(dt, ref move)) Vanish();
        }

        // ticks the attack being played; false when it is over
        bool Swing(float dt, ref Vector3 move)
        {
            if (!attacker.Busy) return false;
            var a = attacker.Current;
            float lunge = attacker.Tick(dt);
            Vector3 to = ToPlayer;
            float dist = to.magnitude;
            if (attacker.CurrentPhase == MeleeAttacker.Phase.Windup)
            {
                if (attacker.PhaseTime < a.windup * a.trackUntil) Face(to, trackSpeed, dt);
                if (leaping && attacker.SetLunge(Mathf.Clamp(dist - 1.3f, 2f, 9f)))
                    attacker.TargetPoint = transform.position + transform.forward * attacker.LungeDistance;
            }
            if (!leaping) lunge = Mathf.Min(lunge, Mathf.Max(0f, dist - 1.0f));
            move += transform.forward * lunge;
            if (attacker.CanCancel && attacker.Busy && index < chain.Length - 1)
            {
                index++;
                attacker.Begin(chain[index]);
            }
            return attacker.Busy;
        }

        void HuntStep(float dt, ref Vector3 move)
        {
            if (stunned > 0f) { stunned -= dt; return; }
            if (attacker.Busy)
            {
                if (!Swing(dt, ref move)) gap = Random.Range(0.35f, 0.9f);
                return;
            }
            if (Time.time >= until) { Vanish(); return; }

            Vector3 to = ToPlayer;
            float dist = to.magnitude;
            Vector3 dir = dist > 1e-3f ? to / dist : transform.forward;
            if (gap > 0f)
            {
                // circle the player while waiting, keeping ~2.6 m
                gap -= dt;
                Vector3 tangent = Vector3.Cross(Vector3.up, dir) * side;
                Vector3 radial = dir * Mathf.Clamp((dist - 2.6f) * 1.2f, -1f, 1f);
                Face(to, turnSpeed, dt);
                move += (tangent + radial).normalized * (strafeSpeed * dt);
                return;
            }
            if (owner.leap != null && dist > 5f && dist < 9f && Random.value < 0.5f)
            {
                StartChain(true, owner.leap);
                return;
            }
            if (dist > 2.8f)
            {
                Face(to, turnSpeed, dt);
                move += dir * (runSpeed * dt);
                return;
            }
            if (Random.value < 0.6f) StartChain(false, owner.slash1, owner.slash2);
            else StartChain(false, owner.heavy);
        }

        void StartChain(bool leap, params AttackData[] attacks)
        {
            chain = attacks;
            index = 0;
            leaping = leap;
            attacker.Begin(chain[0]);
            side = Random.value < 0.5f ? -1f : 1f;
        }
    }
}

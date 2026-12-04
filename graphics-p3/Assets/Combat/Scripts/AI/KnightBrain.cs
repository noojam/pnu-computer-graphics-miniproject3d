// The Knight of Overtime: a humanoid sword fighter in a suit, glasses on the visor, a stack of
// paperwork on the helmet and an approval stamp in the other hand. Work never stops coming: it
// flings memos at you, hurls its sword like a deadline that always comes back, and once it is
// in overtime the workload literally piles on (file boxes rain down) and it rushes through jobs.
//
// Behaviour tree (priority from top to bottom):
//   Engage
//   ├ Sword out       its sword is still flying (Deadline Boomerang) -> sidestep, catch it
//   ├ Overtime!       once, when HP drops under 50 %  -> blast around it; from then on: swings
//   │                 x1.15 faster, pacing x0.75, 4-hit combo, memo double fan, the overtime patterns
//   ├ Punish          player swings within 2.6 m      -> Quick Reply jab               (cooldown 6 s)
//   ├ Rush Job        (overtime) player 5-14 m away   -> three dashing cuts through them (cooldown 13-16 s)
//   ├ Workload        (overtime) player 3-15 m away   -> file boxes rain round them, 3 waves (cooldown 15-18 s)
//   ├ Stamp barrage   (overtime) player 4-13 m away   -> three approval stamps in a row (cooldown 12-15 s)
//   ├ Deadline Boomerang  player 5-13 m away          -> throws the sword past them, it flies back (cooldown 10-13 s)
//   ├ Memo Barrage    player 4-12 m away              -> a fan of memos (overtime: two fans) (cooldown 7-10 s)
//   ├ Approval stamp  player 5-12 m away              -> leap onto them, shockwave     (cooldown 7-10 s)
//   ├ Charge          player farther than 7 m         -> run in + Urgent Request lunge (cooldown 8-10 s)
//   ├ Approach        player out of reach (> 3.2 m)   -> walk in to 2.4 m
//   ├ Pacing          (cooldown 1.6-2.8 s between close attacks)
//   │  └ Pick         weighted: Extra Work combo 3, Last-Minute Slam 2, backstep 1
//   └ Circle          strafe around the player for 1.2-2.4 s
using System.Collections;
using UnityEngine;

namespace Combat.AI
{
    public class KnightBrain : EnemyBrain
    {
        [Header("Attacks")]
        public AttackData[] combo = System.Array.Empty<AttackData>();
        public AttackData[] overtimeCombo = System.Array.Empty<AttackData>();
        public AttackData delayedSlam;
        public AttackData lungeSlash;
        public AttackData quickJab;
        public AttackData approvalStamp;
        public AttackData approvalStampQuick;
        public AttackData overtime;

        [Header("Overwork patterns")]
        public AttackData memoBarrage;
        public AttackData deadlineThrow;
        public AttackData workload;
        public AttackData[] rushJob = System.Array.Empty<AttackData>();

        [Header("Overtime (phase 2)")]
        [Range(0f, 1f)] public float overtimeAt = 0.5f;
        public float overtimeSpeed = 1.15f;
        public float overtimePacing = 0.75f;

        [Header("Shots")]
        public Transform weaponSocket;            // the sword (copied for the throw, hidden while it flies)
        public Material paperMaterial, boxMaterial;
        public float memoSpeed = 12f;
        public float swordSpeed = 17f;

        /// <summary>Phase 2: under half HP and the declaration has been made.</summary>
        public bool Overtime { get; private set; }
        bool BelowHalf => Health && Health.Hp < Health.maxHp * overtimeAt;
        public bool SwordOut => swordShot != null;

        Cooldown<EnemyBrain> pacing;
        const float StampShort = 1.3f;   // AttackLibrary.KnightStampCentre.z: the shockwave lands on the player
        Projectiles gun;
        Projectiles.Shot swordShot;
        Renderer[] swordRenderers = System.Array.Empty<Renderer>();
        int memoFans;

        protected override void Awake()
        {
            base.Awake();
            gun = GetComponent<Projectiles>();
            if (weaponSocket) swordRenderers = weaponSocket.GetComponentsInChildren<Renderer>(true);
        }

        protected override Node<EnemyBrain> BuildTree()
        {
            pacing = new Cooldown<EnemyBrain>("Pacing", 1.6f, 2.8f,
                new WeightedRandom<EnemyBrain>("Pick",
                    (3f, new AttackChain("Extra Work combo", () => Overtime ? overtimeCombo : combo)),
                    (2f, new AttackChain("Last-Minute Slam", () => new[] { delayedSlam })),
                    (1f, new Backstep("Backstep", 2.6f, 0.45f))));

            return new Selector<EnemyBrain>("Engage",
                new Sequence<EnemyBrain>("Sword out",
                    new Condition<EnemyBrain>("thrown", b => SwordOut),
                    new AwaitSword("Wait for the catch", this)),
                new Sequence<EnemyBrain>("Overtime!",
                    new Condition<EnemyBrain>("HP < 50%", b => BelowHalf && !Overtime),
                    new Do<EnemyBrain>("declare", b => EnterOvertime()),
                    new AttackChain("Overtime!", () => new[] { overtime })),
                new Sequence<EnemyBrain>("Punish",
                    new Condition<EnemyBrain>("player swings close", b => b.PlayerAttacking && b.Dist < 2.6f),
                    new Cooldown<EnemyBrain>("cd", 6f, 6f, new AttackChain("Quick Reply", () => new[] { quickJab }))),
                new Sequence<EnemyBrain>("Rush Job",
                    new Condition<EnemyBrain>("overtime, 5-14m", b => Overtime && rushJob.Length > 0 && b.Dist > 5f && b.Dist < 14f),
                    new Cooldown<EnemyBrain>("cd", 13f, 16f,
                        new Sequence<EnemyBrain>("Rush",
                            new Do<EnemyBrain>("call", b => b.Announce("급한 업무")),
                            new AttackChain("Rush Job x3", () => rushJob,
                                            aimLanding: true, landShort: -2f, minLeap: 4f, maxLeap: 11f)))),
                new Sequence<EnemyBrain>("Workload",
                    new Condition<EnemyBrain>("overtime, 3-15m", b => Overtime && workload != null && b.Dist > 3f && b.Dist < 15f),
                    new Cooldown<EnemyBrain>("cd", 15f, 18f,
                        new Sequence<EnemyBrain>("Pile on",
                            new Do<EnemyBrain>("call", b => b.Announce("업무 폭탄")),
                            new AttackChain("Workload", () => new[] { workload }, onActive: (b, a) => StartCoroutine(RainWork()))))),
                new Sequence<EnemyBrain>("Stamp barrage",
                    new Condition<EnemyBrain>("overtime, 4-13m", b => Overtime && b.Dist > 4f && b.Dist < 13f),
                    new Cooldown<EnemyBrain>("cd", 12f, 15f,
                        new AttackChain("Stamp x3", () => new[] { approvalStampQuick, approvalStampQuick, approvalStamp },
                                        aimLanding: true, landShort: StampShort, minLeap: 1.5f, maxLeap: 11f))),
                new Sequence<EnemyBrain>("Deadline Boomerang",
                    new Condition<EnemyBrain>("5-13m", b => deadlineThrow != null && b.Dist > 5f && b.Dist < 13f),
                    new Cooldown<EnemyBrain>("cd", 10f, 13f,
                        new Sequence<EnemyBrain>("Throw",
                            new Do<EnemyBrain>("call", b => b.Announce("마감 부메랑")),
                            new AttackChain("Deadline Boomerang", () => new[] { deadlineThrow }, onActive: ThrowSword)))),
                new Sequence<EnemyBrain>("Memo Barrage",
                    new Condition<EnemyBrain>("4-12m", b => memoBarrage != null && b.Dist > 4f && b.Dist < 12f),
                    new Cooldown<EnemyBrain>("cd", 7f, 10f,
                        new Sequence<EnemyBrain>("Memos",
                            new Do<EnemyBrain>("call", b => { memoFans = 0; b.Announce("메모 폭격"); }),
                            new AttackChain("Memo Barrage", () => Overtime ? new[] { memoBarrage, memoBarrage } : new[] { memoBarrage },
                                            onActive: FlingMemos)))),
                new Sequence<EnemyBrain>("Approval stamp",
                    new Condition<EnemyBrain>("5-12m", b => b.Dist > 5f && b.Dist < 12f),
                    new Cooldown<EnemyBrain>("cd", 7f, 10f,
                        new AttackChain("Approval Stamp", () => new[] { approvalStamp },
                                        aimLanding: true, landShort: StampShort, minLeap: 2.5f, maxLeap: 11f))),
                new Sequence<EnemyBrain>("Charge",
                    new Condition<EnemyBrain>("far > 7m", b => b.Dist > 7f),
                    new Cooldown<EnemyBrain>("cd", 8f, 10f,
                        new Sequence<EnemyBrain>("Run in + lunge",
                            new ChargeIn("Charge", 3.4f, 2.5f),
                            new AttackChain("Urgent Request", () => new[] { lungeSlash })))),
                new Sequence<EnemyBrain>("Approach",
                    new Condition<EnemyBrain>("out of reach > 3.2m", b => b.Dist > 3.2f),
                    new MoveTo("Walk in", 2.4f, 4f)),
                pacing,
                new Strafe("Circle", 1.2f, 2.4f, 2.8f));
        }

        void EnterOvertime()
        {
            Overtime = true;
            Attacker.speed = overtimeSpeed;
            if (pacing != null) pacing.scale = overtimePacing;
        }

        protected override void Update()
        {
            base.Update();
            // lanes on the ground: where the sword will fly, where each rush cut goes
            var atk = Attacker;
            if (!atk.Busy || atk.CurrentPhase != MeleeAttacker.Phase.Windup) return;
            if (atk.Current == deadlineThrow)
                TelegraphView.Lane(transform.position, ThrowTarget(), 1.2f, atk.PhaseProgress);
            else if (System.Array.IndexOf(rushJob, atk.Current) >= 0)
                TelegraphView.Lane(transform.position, atk.TargetPoint, 1.5f, atk.PhaseProgress);
        }

        protected override void OnRespawned()
        {
            Overtime = false;
            Attacker.speed = 1f;
            if (pacing != null) pacing.scale = 1f;
            StopAllCoroutines();
            if (gun) gun.Clear();
            CatchSword(null);
        }

        // ------------------------------------------------------------------ shots
        Vector3 Hand => weaponSocket ? weaponSocket.position : transform.position + Vector3.up * 1.3f;

        // Memo Barrage: a fan of spinning sheets from the sword hand (the second fan fills the gaps)
        void FlingMemos(EnemyBrain b, AttackData a)
        {
            if (!gun || !paperMaterial) return;
            int n = Overtime ? 7 : 5;
            float step = Overtime ? 9f : 11f;
            float offset = memoFans++ % 2 == 1 ? step * 0.5f : 0f;
            Vector3 from = Hand;
            Vector3 aim = (Player ? Player.transform.position + Vector3.up * 1.0f : from + transform.forward) - from;
            aim.y = Mathf.Clamp(aim.y, -0.3f, 0.3f);   // a gentle downward slope at most
            for (int i = 0; i < n; i++)
            {
                float yaw = (i - (n - 1) * 0.5f) * step + offset;
                Vector3 dir = Quaternion.AngleAxis(yaw, Vector3.up) * aim;
                var sheet = Projectiles.Visual(PrimitiveType.Cube, paperMaterial, new Vector3(0.34f, 0.02f, 0.44f), gameObject.layer);
                var s = gun.Straight(sheet, from, dir, memoSpeed, 0.26f, 12f, 0.7f, 18f, "memo");
                s.spinAxis = Random.onUnitSphere;
                s.spin = Random.Range(500f, 800f);
            }
            if (CombatFx.I) CombatFx.I.Play(ProceduralSfx.Whoosh, 0.6f, 1.25f);
        }

        // Deadline Boomerang: past the player, the sword turns and homes back to the hand
        Vector3 ThrowTarget()
        {
            Vector3 dir = transform.forward;
            dir.y = 0f;
            float range = Mathf.Clamp(Dist + 2.5f, 6f, 13f);
            return transform.position + dir.normalized * range + Vector3.up * 1.0f;
        }

        void ThrowSword(EnemyBrain b, AttackData a)
        {
            if (!gun || !weaponSocket || SwordOut) return;
            var copy = Instantiate(weaponSocket.gameObject);
            copy.name = "Thrown sword";
            var vis = copy.transform;
            vis.localScale = weaponSocket.lossyScale;
            Vector3 flat = transform.forward;
            flat.y = 0f;
            vis.rotation = Quaternion.LookRotation(Vector3.Cross(Vector3.up, flat.normalized));   // blade flat, sideways
            swordShot = gun.Boomerang(vis, Hand, ThrowTarget(), swordSpeed, () => Hand, 0.6f, 22f, 1.6f, "Deadline Boomerang");
            swordShot.spinAxis = Vector3.up;
            swordShot.spin = 1100f;
            swordShot.onEnd = CatchSword;
            ShowSword(false);
            if (CombatFx.I) CombatFx.I.Play(ProceduralSfx.BigWhoosh, 0.8f, 1.2f);
        }

        void CatchSword(Projectiles.Shot s)
        {
            if (s != null && s != swordShot) return;
            bool wasOut = swordShot != null;
            swordShot = null;
            ShowSword(true);
            if (wasOut && CombatFx.I && !Health.IsDead)
            {
                CombatFx.I.Sparks(Hand, Vector3.up, 10, new Color(1.6f, 0.6f, 0.3f), 3f);
                CombatFx.I.Play(ProceduralSfx.Hit, 0.5f, 1.4f);
            }
        }

        void ShowSword(bool on)
        {
            foreach (var r in swordRenderers) if (r) r.enabled = on;
        }

        // Workload: three waves of file boxes fall round the player (the first right where they are going)
        IEnumerator RainWork()
        {
            for (int w = 0; w < 3; w++)
            {
                if (!Player || Health.IsDead || !gun) yield break;
                Vector3 p = Player.transform.position;
                int n = w == 0 ? 1 : (w == 1 ? 3 : 4);
                float start = Random.Range(0f, 360f);
                for (int i = 0; i < n; i++)
                {
                    Vector3 at = w == 0 || i == 0
                        ? p + PlayerVelocity * 0.8f
                        : p + Quaternion.Euler(0f, start + i * 360f / n, 0f) * Vector3.forward * Random.Range(2.0f, 3.4f);
                    at.y = p.y;
                    var box = Projectiles.Visual(PrimitiveType.Cube, boxMaterial ? boxMaterial : paperMaterial,
                                                 new Vector3(0.95f, 0.65f, 0.75f), gameObject.layer);
                    var s = gun.Lob(box, at + Vector3.up * 13f, at, 1.15f, 0f, 1.35f, 22f, 1.6f, "workload");
                    s.spinAxis = Random.onUnitSphere;
                    s.spin = Random.Range(60f, 140f);
                }
                if (CombatFx.I) CombatFx.I.Play(ProceduralSfx.Whoosh, 0.4f, 0.7f);
                yield return new WaitForSeconds(0.6f);
            }
        }

        /// <summary>Sword out: keeps its distance, sidestepping, until the sword is back in its hand.</summary>
        sealed class AwaitSword : Act<EnemyBrain>
        {
            readonly KnightBrain k;
            float t, side;

            public AwaitSword(string name, KnightBrain k) : base(name) => this.k = k;

            protected override void Enter(EnemyBrain b)
            {
                t = 0f;
                side = Random.value < 0.5f ? -1f : 1f;
            }

            protected override Status Update(EnemyBrain b, float dt)
            {
                t += dt;
                if (!k.SwordOut) return Status.Success;
                if (t > 5f) { k.CatchSword(null); return Status.Success; }   // never stuck without it
                Vector3 tangent = Vector3.Cross(Vector3.up, b.DirToPlayer) * side;
                Vector3 radial = b.DirToPlayer * Mathf.Clamp((b.Dist - 6f) * 0.8f, -1f, 1f);
                b.Face(b.ToPlayer, b.turnSpeed, dt);
                b.Move((tangent + radial).normalized * (b.walkSpeed * dt), dt);
                return Status.Running;
            }
        }
    }
}

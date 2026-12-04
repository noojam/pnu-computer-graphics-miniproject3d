// The Deadline Clock: a giant alarm clock on stubby legs, the worry of running out of time.
// Slow on its feet, but it never lets distance save you: from afar it drops countdown circles under
// the player; up close it chops with its hands and rings its bells. Half-dead it is Overdue: the
// face burns red, the clock runs at double speed, and it starts skipping through time (vanishes and
// reappears behind the player).
//
// Behaviour tree (priority from top to bottom):
//   Engage
//   ├ Overdue!        once, when HP drops under 50 %: blast + a burst of alarm rings, then faster,
//   │                 shorter pacing, 3-hit Tick-Tock-Tick, double Minute Sweep, more and faster bombs
//   ├ Time skip       (overdue) player farther than 4.5 m -> vanish, reappear behind them, chop (9-12 s)
//   ├ Behind          player behind it within 4.5 m       -> Minute Sweep                        (5-6 s)
//   ├ Alarm           player within 7 m                   -> alarm rings along the ground        (11-14 s)
//   ├ Countdown       player farther than 5 m             -> 3 (5) countdown circles under them  (8-11 s)
//   ├ Approach        player out of reach (> 3.8 m)       -> waddle in to 3 m
//   ├ Pacing          (1.8-3 s between close attacks; x0.7 when overdue)
//   │  └ Pick         weighted: Tick-Tock 3, Minute Sweep 2, Time's Up 2
//   └ Circle          side-step round the player at 3.4 m
using UnityEngine;

namespace Combat.AI
{
    public class ClockBrain : EnemyBrain
    {
        [Header("Attacks")]
        public ClockAttackData tick, tock, tickAgain, sweep, sweepOverdue, timesUp, countdown, alarm, overdueBlast, skipChop;

        [Header("Countdown circles")]
        public int bombs = 3;
        public int overdueBombs = 5;
        public float bombInterval = 0.45f, bombRadius = 2.2f, bombFuse = 1.8f, overdueFuse = 1.45f;

        [Header("Alarm rings")]
        public int alarmWaves = 3;
        public int overdueWaves = 4;
        [Tooltip("Seconds between rings. A jump stays above a ring for ~0.5 s and lasts ~0.7 s, so keep this "
               + "above ~0.8 s or the next ring hits as the player lands")]
        public float waveInterval = 0.95f;
        public float overdueWaveInterval = 0.8f;
        public float waveSpeed = 8.5f, waveReach = 15f;

        [Header("Overdue (second phase)")]
        [Range(0f, 1f)] public float overdueAt = 0.5f;
        public float overdueSpeed = 1.2f;
        public float overduePacing = 0.7f;
        [Tooltip("A time skip lands no farther than this from the middle of the room")]
        public float arenaRadius = 14.5f;

        public bool Overdue { get; private set; }
        /// <summary>Gone during a time skip: cannot be hit.</summary>
        public bool Vanished { get; set; }

        GroundHazards hazards;
        ClockAnimator anim;
        Cooldown<EnemyBrain> pacing;
        bool declared;

        protected override void Awake()
        {
            base.Awake();
            hazards = GetComponent<GroundHazards>();
            anim = GetComponent<ClockAnimator>();
            Health.invulnerable = () => Vanished;
        }

        bool HalfDead => Health && Health.Hp < Health.maxHp * overdueAt;

        Vector3 PlayerFeet => Player ? Player.transform.position : transform.position + transform.forward * 3f;

        void DropBombs(EnemyBrain b, AttackData a)
        {
            if (!hazards) return;
            hazards.Countdown(Overdue ? overdueBombs : bombs, bombInterval, bombRadius, Overdue ? overdueFuse : bombFuse, () => PlayerFeet);
        }

        void RingAlarm(EnemyBrain b, AttackData a)
        {
            if (!hazards) return;
            hazards.Waves(Overdue ? overdueWaves : alarmWaves, Overdue ? overdueWaveInterval : waveInterval, waveSpeed, waveReach);
        }

        protected override Node<EnemyBrain> BuildTree()
        {
            pacing = new Cooldown<EnemyBrain>("Pacing", 1.8f, 3.0f,
                new WeightedRandom<EnemyBrain>("Pick",
                    (3f, new AttackChain("Tick-Tock", () => Overdue ? new AttackData[] { tick, tock, tickAgain } : new AttackData[] { tick, tock })),
                    (2f, new AttackChain("Minute Sweep", () => new AttackData[] { Overdue ? sweepOverdue : sweep })),
                    (2f, new AttackChain("Time's Up", () => new AttackData[] { timesUp }))));

            return new Selector<EnemyBrain>("Engage",
                new Sequence<EnemyBrain>("Overdue!",
                    new Condition<EnemyBrain>("HP < 50%", b => HalfDead && !declared),
                    new Do<EnemyBrain>("declare", b => { EnterOverdue(); b.Announce("마감 초과!"); }),
                    new AttackChain("Overdue!", () => new AttackData[] { overdueBlast }, onActive: RingAlarm)),
                new Sequence<EnemyBrain>("Time skip",
                    new Condition<EnemyBrain>("overdue, > 4.5m", b => Overdue && b.Dist > 4.5f),
                    new Cooldown<EnemyBrain>("cd", 9f, 12f,
                        new Sequence<EnemyBrain>("Skip",
                            new Do<EnemyBrain>("call", b => b.Announce("시간 도약")),
                            new TimeSkip("Vanish", this),
                            new AttackChain("Out of Time", () => new AttackData[] { skipChop })))),
                new Sequence<EnemyBrain>("Behind",
                    new Condition<EnemyBrain>("player behind < 4.5m", b => b.AngleToPlayer > 110f && b.Dist < 4.5f),
                    new Cooldown<EnemyBrain>("cd", 5f, 6f, new AttackChain("Minute Sweep", () => new AttackData[] { Overdue ? sweepOverdue : sweep }))),
                new Sequence<EnemyBrain>("Alarm",
                    new Condition<EnemyBrain>("< 7m", b => b.Dist < 7f),
                    new Cooldown<EnemyBrain>("cd", 11f, 14f, new Sequence<EnemyBrain>("Ring",
                        new Do<EnemyBrain>("call", b => b.Announce("울리는 알람")),
                        new AttackChain("Alarm", () => new AttackData[] { alarm }, onActive: RingAlarm)))),
                new Sequence<EnemyBrain>("Countdown",
                    new Condition<EnemyBrain>("> 5m", b => b.Dist > 5f),
                    new Cooldown<EnemyBrain>("cd", 8f, 11f, new Sequence<EnemyBrain>("Bombs",
                        new Do<EnemyBrain>("call", b => b.Announce("카운트다운")),
                        new AttackChain("Countdown", () => new AttackData[] { countdown }, onActive: DropBombs)))),
                new Sequence<EnemyBrain>("Approach",
                    new Condition<EnemyBrain>("out of reach > 3.8m", b => b.Dist > 3.8f),
                    new MoveTo("Waddle in", 3.0f, 5f)),
                pacing,
                new Strafe("Circle", 1.4f, 2.4f, 3.4f));
        }

        void EnterOverdue()
        {
            declared = true;
            Overdue = true;
            Attacker.speed = overdueSpeed;
            if (pacing != null) pacing.scale = overduePacing;
            if (anim) anim.overdue = true;
        }

        protected override void OnRespawned()
        {
            declared = false;
            Overdue = false;
            Vanished = false;
            Attacker.speed = 1f;
            if (pacing != null) pacing.scale = 1f;
            if (anim) { anim.overdue = false; anim.presence = 1f; }
            if (hazards) hazards.Clear();
        }

        // ------------------------------------------------------------------ time skip
        /// <summary>Shrinks away to nothing (cannot be hit), a countdown circle marks where it will come
        /// back (behind the player), then it pops up there facing them.</summary>
        sealed class TimeSkip : Act<EnemyBrain>
        {
            const float Out = 0.45f, Mark = 0.75f, In = 0.25f;
            readonly ClockBrain clock;
            float t;
            Vector3 dest;
            bool marked, warped;

            public TimeSkip(string name, ClockBrain clock) : base(name) => this.clock = clock;

            public override string Info => !marked ? "out" : !warped ? "mark" : "in";

            protected override void Enter(EnemyBrain b)
            {
                t = 0f;
                marked = warped = false;
                clock.Vanished = true;
                if (CombatFx.I)
                {
                    CombatFx.I.Play(ProceduralSfx.Whoosh, 0.6f, 0.7f);
                    CombatFx.I.Embers(b.transform.position + Vector3.up * 2f, 16, new Color(1f, 0.75f, 0.3f), 1.4f, 3f);
                }
            }

            protected override Status Update(EnemyBrain b, float dt)
            {
                t += dt;
                b.Move(Vector3.zero, dt);
                var anim = clock.anim;
                if (t < Out)
                {
                    if (anim) anim.presence = 1f - Mathf.SmoothStep(0f, 1f, t / Out);
                    return Status.Running;
                }
                if (t < Out + Mark)
                {
                    if (anim) anim.presence = 0f;
                    if (!marked)
                    {
                        marked = true;
                        dest = Destination(b);
                        if (CombatFx.I) CombatFx.I.Gather(dest + Vector3.up * 1.5f, 24, new Color(1f, 0.8f, 0.35f), 1.6f, Mark);
                    }
                    TelegraphView.Countdown(dest, 1.6f, (t - Out) / Mark);
                    return Status.Running;
                }
                if (!warped)
                {
                    warped = true;
                    Vector3 face = clock.PlayerFeet - dest;
                    face.y = 0f;
                    b.Warp(dest, face.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(face) : b.transform.rotation);
                    clock.Vanished = false;
                    if (CombatFx.I)
                    {
                        CombatFx.I.Dust(dest, 10, 1.4f);
                        CombatFx.I.Play(ProceduralSfx.Tick, 1f, 0.7f);
                    }
                }
                float u = (t - Out - Mark) / In;
                if (anim) anim.presence = Mathf.SmoothStep(0f, 1f, u);
                return u >= 1f ? Status.Success : Status.Running;
            }

            protected override void Exit(EnemyBrain b)
            {
                clock.Vanished = false;
                if (clock.anim) clock.anim.presence = 1f;
            }

            // behind the player (away from where they face), else to a side, kept inside the room
            Vector3 Destination(EnemyBrain b)
            {
                Vector3 p = clock.PlayerFeet;
                Vector3 f = b.Player ? b.Player.transform.forward : -b.DirToPlayer;
                f.y = 0f;
                f = f.sqrMagnitude > 1e-4f ? f.normalized : Vector3.forward;
                Vector3 r = Vector3.Cross(Vector3.up, f);
                Vector3 centre = b.SpawnPosition;
                foreach (var dir in new[] { -f, r, -r, f })
                {
                    Vector3 q = p + dir * 2.8f;
                    Vector3 off = q - centre;
                    off.y = 0f;
                    if (off.magnitude > clock.arenaRadius) q = centre + off.normalized * clock.arenaRadius;
                    q.y = b.transform.position.y;
                    Vector3 d = q - p;
                    d.y = 0f;
                    if (d.magnitude >= 2.3f) return q;
                }
                return b.transform.position;
            }
        }
    }
}

// Worrymaw, the worry monster: a four-legged beast covered in eyes - the worry that keeps watching
// you and won't let you go. Its patterns are slow and readable, but it doesn't let you rest: it takes
// to the air on bat wings and shoots from its eyes, sends its eyes out after you, sweeps the ground
// with a beam from its stare. Half-dead, it panics: it grows to 1.3x, every eye opens wide, and its
// thoughts start racing (spirals of bolts).
//
// Behaviour tree (priority from top to bottom):
//   Engage
//   ├ Opening scream    first time it sees the player
//   ├ Enrage scream     once, when HP drops under 50 % (grows x1.3, eyes wide; then shorter pacing,
//   │                   3-hit claw combo, Spiral Thought, Dread Pulse, double gaze, double Panic Rush)
//   ├ Behind            player behind it within 5.5 m      -> Tail of Doubt / Spiral Thought  (cooldown 4-5 s)
//   ├ Restless Flight   after 10 s of fighting, 4-18 m     -> takes off, circles the player shooting eye
//   │                                                         bolts (enraged: + falling doubts), dives onto
//   │                                                         them: Crash Landing             (cooldown 17-21 s, x0.7)
//   ├ Dread pulse       (enraged) player within 6 m        -> shockwave all around it         (cooldown 10-13 s)
//   ├ Racing Thoughts   (enraged) player within 11 m       -> spins, spirals of bolts         (cooldown 14-17 s)
//   ├ Prying Eyes       4-15 m, no eyes out                -> 3 (4) eyes fly out and shoot    (cooldown 16-20 s)
//   ├ Dread Gaze        6-14 m                             -> a beam sweeps the ground ahead  (cooldown 9-12 s)
//   ├ Charge            player farther than 11 m (8 m enraged) -> Panic Rush (enraged: turn, rush again)
//   ├ Leap              player 6-14 m away                 -> What-If Leap onto them          (cooldown 7-10 s)
//   ├ Approach          player out of reach (> 4.6 m)      -> prowl in to 3.4 m
//   ├ Pacing            (cooldown 2-3.4 s between close attacks; x0.7 when enraged)
//   │  └ Pick           weighted: claw combo 3, bite 2, Heavy Heart 2, tail 1
//   └ Prowl             circle at 4.2 m for 1.5-3 s
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Combat.AI
{
    public class BeastBrain : EnemyBrain
    {
        [Header("Attacks")]
        public BeastAttackData swipeR, swipeL, crush, bite, groundPound, tailSweep, leapSlam, charge, roar;
        public BeastAttackData dreadGaze, crashLanding, pryingEyes;
        [Header("Enraged attacks")]
        public BeastAttackData dreadPulse, spiralThought, chargeAgain, dreadGazeBack, racingThoughts;

        [Header("Phases")]
        [Range(0f, 1f)] public float enrageAt = 0.5f;
        public float enragedPacing = 0.7f;
        [Tooltip("Body scale once enraged (grows during the enrage scream)")]
        public float enragedScale = 1.3f;
        public float growSpeed = 0.4f;   // scale per second

        [Header("Flight")]
        public float flyHeight = 5.2f;
        public float hoverDistance = 8f;
        public float hoverSpeed = 4.5f;
        public float hoverTime = 5.5f, enragedHoverTime = 7f;
        public float volleyEvery = 1.4f;
        [Tooltip("Keeps to this radius around its spawn point (the room)")]
        public float arenaRadius = 14.5f;

        [Header("Shots")]
        public Material boltMaterial;
        public Material eyeMaterial, pupilMaterial;
        public float boltSpeed = 15f;

        public bool Enraged => Health && Health.Hp < Health.maxHp * enrageAt;
        public bool Flying => wantFlight > 0f;

        bool roared, enrageRoared;
        float size = 1f, firstSight = -1f;
        float wantAltitude, wantFlight, nextThought;
        bool altitudeDirect;
        Cooldown<EnemyBrain> pacing, flightCd;
        WatchingEyes eyes;
        BeastAnimator anim;
        Projectiles gun;
        readonly List<FloatingEye> prying = new();

        protected override void Awake()
        {
            base.Awake();
            eyes = GetComponent<WatchingEyes>();
            anim = GetComponent<BeastAnimator>();
            gun = GetComponent<Projectiles>();
            Health.Died += PopEyes;
        }

        float FightTime => firstSight < 0f ? 0f : Time.time - firstSight;
        int EyesOut
        {
            get
            {
                prying.RemoveAll(e => !e || !e.Alive);
                return prying.Count;
            }
        }

        BeastAttackData Tail() => Enraged && spiralThought != null ? spiralThought : tailSweep;

        protected override Node<EnemyBrain> BuildTree()
        {
            pacing = new Cooldown<EnemyBrain>("Pacing", 2.0f, 3.4f,
                new WeightedRandom<EnemyBrain>("Pick",
                    (3f, new AttackChain("Claw combo", () => Enraged ? new AttackData[] { swipeR, swipeL, crush } : new AttackData[] { swipeR, swipeL })),
                    (2f, new AttackChain("Gnawing Bite", () => new AttackData[] { bite })),
                    (2f, new AttackChain("Heavy Heart", () => new AttackData[] { groundPound })),
                    (1f, new AttackChain("Tail", () => new AttackData[] { Tail() }))));
            flightCd = new Cooldown<EnemyBrain>("cd", 17f, 21f,
                new Sequence<EnemyBrain>("Fly",
                    new Flight("Restless Flight", this),
                    new AttackChain("Crash Landing", () => new AttackData[] { crashLanding })));

            return new Selector<EnemyBrain>("Engage",
                new Sequence<EnemyBrain>("Opening scream",
                    new Condition<EnemyBrain>("first sight", b => !roared),
                    new Do<EnemyBrain>("mark", b => { roared = true; firstSight = Time.time; }),
                    new AttackChain("Scream", () => new AttackData[] { roar })),
                new Sequence<EnemyBrain>("Enrage scream",
                    new Condition<EnemyBrain>("HP < 50%", b => Enraged && !enrageRoared),
                    new Do<EnemyBrain>("mark", b => { enrageRoared = true; b.Announce("공황"); }),
                    new AttackChain("Scream", () => new AttackData[] { roar })),
                new Sequence<EnemyBrain>("Behind",
                    new Condition<EnemyBrain>("player behind < 5.5m", b => b.AngleToPlayer > 110f && b.Dist < 5.5f),
                    new Cooldown<EnemyBrain>("cd", 4f, 5f, new AttackChain("Tail", () => new AttackData[] { Tail() }))),
                new Sequence<EnemyBrain>("Restless Flight",
                    new Condition<EnemyBrain>("10 s in, 4-18m", b => FightTime > 10f && b.Dist > 4f && b.Dist < 18f),
                    flightCd),
                new Sequence<EnemyBrain>("Dread pulse",
                    new Condition<EnemyBrain>("enraged, < 6m", b => Enraged && dreadPulse != null && b.Dist < 6f),
                    new Cooldown<EnemyBrain>("cd", 10f, 13f, new AttackChain("Dread Pulse", () => new AttackData[] { dreadPulse }))),
                new Sequence<EnemyBrain>("Racing Thoughts",
                    new Condition<EnemyBrain>("enraged, < 11m", b => Enraged && racingThoughts != null && b.Dist < 11f),
                    new Cooldown<EnemyBrain>("cd", 14f, 17f,
                        new Sequence<EnemyBrain>("Race",
                            new Do<EnemyBrain>("call", b => b.Announce("꼬리를 무는 생각")),
                            new AttackChain("Racing Thoughts", () => new AttackData[] { racingThoughts })))),
                new Sequence<EnemyBrain>("Prying Eyes",
                    new Condition<EnemyBrain>("4-15m, none out", b => b.Dist > 4f && b.Dist < 15f && EyesOut == 0 && pryingEyes != null),
                    new Cooldown<EnemyBrain>("cd", 16f, 20f,
                        new Sequence<EnemyBrain>("Eyes",
                            new Do<EnemyBrain>("call", b => b.Announce("엿보는 눈")),
                            new AttackChain("Prying Eyes", () => new AttackData[] { pryingEyes }, onActive: SendEyes)))),
                new Sequence<EnemyBrain>("Dread Gaze",
                    new Condition<EnemyBrain>("6-14m", b => b.Dist > 6f && b.Dist < 14f && dreadGaze != null),
                    new Cooldown<EnemyBrain>("cd", 9f, 12f,
                        new Sequence<EnemyBrain>("Gaze",
                            new Do<EnemyBrain>("call", b => b.Announce("공포의 시선")),
                            new AttackChain("Dread Gaze", () => Enraged && dreadGazeBack != null
                                ? new AttackData[] { dreadGaze, dreadGazeBack } : new AttackData[] { dreadGaze })))),
                new Sequence<EnemyBrain>("Charge",
                    new Condition<EnemyBrain>("far", b => b.Dist > (Enraged ? 8f : 11f)),
                    new Cooldown<EnemyBrain>("cd", 9f, 12f,
                        new Sequence<EnemyBrain>("Panic Rush",
                            new AttackChain("Panic Rush", () => new AttackData[] { charge }),
                            new Selector<EnemyBrain>("Again?",
                                new Sequence<EnemyBrain>("Turn and rush",
                                    new Condition<EnemyBrain>("enraged", b => Enraged && chargeAgain != null),
                                    new TurnToFace("Turn round", 260f, 15f, 1.2f),
                                    new AttackChain("Panic Rush again", () => new AttackData[] { chargeAgain })),
                                new Condition<EnemyBrain>("calm", b => true))))),
                new Sequence<EnemyBrain>("Leap",
                    new Condition<EnemyBrain>("6-14m", b => b.Dist > 6f && b.Dist < 14f),
                    new Cooldown<EnemyBrain>("cd", 7f, 10f,
                        new AttackChain("What-If Leap", () => new AttackData[] { leapSlam },
                                        aimLanding: true, landShort: BeastBody.ShockwaveCentre.z, minLeap: 3f, maxLeap: 11f))),
                new Sequence<EnemyBrain>("Approach",
                    new Condition<EnemyBrain>("out of reach > 4.6m", b => b.Dist > 4.6f),
                    new MoveTo("Prowl in", 3.4f, 5f)),
                pacing,
                new Strafe("Prowl", 1.5f, 3f, 4.2f));
        }

        protected override void Update()
        {
            float dt = Time.deltaTime;
            if (pacing != null) pacing.scale = Enraged ? enragedPacing : 1f;
            if (flightCd != null) flightCd.scale = Enraged ? 0.7f : 1f;
            // panic: grows during the enrage scream, every eye wide open
            float want = enrageRoared ? enragedScale : 1f;
            if (!Mathf.Approximately(size, want))
            {
                size = Mathf.MoveTowards(size, want, growSpeed * dt);
                transform.localScale = Vector3.one * size;
            }
            if (eyes) eyes.wide = enrageRoared;
            if (anim && dt > 0f)
            {
                if (!altitudeDirect) anim.altitude = Mathf.MoveTowards(anim.altitude, wantAltitude, 3.5f * dt);
                anim.flight = Mathf.MoveTowards(anim.flight, wantFlight, 1.6f * dt);
            }
            RaceThoughts();
            base.Update();
        }

        protected override void OnRespawned()
        {
            roared = false;
            enrageRoared = false;
            firstSight = -1f;
            size = 1f;
            transform.localScale = Vector3.one;
            wantAltitude = wantFlight = 0f;
            altitudeDirect = false;
            if (anim) { anim.altitude = 0f; anim.flight = 0f; }
            StopAllCoroutines();
            PopEyes();
            if (gun) gun.Clear();
        }

        // ------------------------------------------------------------------ shots
        Vector3 PlayerChest => Player ? Player.transform.position + Vector3.up * 1.1f : transform.position + transform.forward * 5f;

        Transform Bolt(float size) => Projectiles.Visual(PrimitiveType.Sphere, boltMaterial, Vector3.one * size, gameObject.layer);

        /// <summary>Glare: a few eyes glint, then each shoots a bolt at the player (aimed a little ahead).</summary>
        void FireVolley(int count, bool doubts)
        {
            if (!gun) return;
            var sources = eyes && eyes.eyes.Length > 0 ? eyes.eyes : new[] { transform };
            for (int i = 0; i < count; i++)
                StartCoroutine(Glint(sources[Random.Range(0, sources.Length)], 0.12f * i));
            if (!doubts || !Player) return;
            for (int i = 0; i < 3; i++)   // falling doubts: lobbed orbs landing round the player
            {
                Vector3 at = Player.transform.position + PlayerVelocity * 0.6f + (i == 0 ? Vector3.zero : Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward * Random.Range(1.8f, 3.4f));
                at = InArena(at);
                at.y = Player.transform.position.y;
                Vector3 from = transform.position + Vector3.up * (anim ? anim.altitude + 2f : 3f);
                gun.Lob(Bolt(0.6f), from, at, 1.25f + 0.15f * i, 3f, 1.7f, 20f, 1.4f, "falling doubt");
            }
        }

        IEnumerator Glint(Transform eye, float delay)
        {
            if (delay > 0f) yield return new WaitForSeconds(delay);
            if (!eye || Health.IsDead) yield break;
            if (CombatFx.I) CombatFx.I.Flash(eye.position, 1.3f, new Color(2.4f, 1.6f, 0.3f));
            yield return new WaitForSeconds(0.38f);
            if (!eye || Health.IsDead || !gun) yield break;
            Vector3 from = eye.position;
            Vector3 aim = Projectiles.Lead(from, PlayerChest, PlayerVelocity, boltSpeed, 0.7f);
            gun.Straight(Bolt(0.34f), from, aim - from, boltSpeed, 0.22f, 14f, 1f, 30f, "eye bolt");
            if (CombatFx.I) CombatFx.I.Play(ProceduralSfx.Whoosh, 0.35f, 1.7f);
        }

        // Prying Eyes: they burst out of the body and fly to the player
        void SendEyes(EnemyBrain b, AttackData a)
        {
            if (!gun || !eyeMaterial) return;
            int n = Enraged ? 3 : 2;
            float start = Random.Range(0f, 360f);
            var sources = eyes ? eyes.eyes : System.Array.Empty<Transform>();
            for (int i = 0; i < n; i++)
            {
                Vector3 from = sources.Length > 0 ? sources[Random.Range(0, sources.Length)].position : transform.position + Vector3.up * 2f;
                prying.Add(FloatingEye.Spawn(gun, from, start + i * 360f / n, Enraged ? 11f : 9f, 1.6f + 0.55f * i,
                                             eyeMaterial, pupilMaterial, boltMaterial, gameObject.layer));
            }
            if (ThirdPersonCamera.Instance) ThirdPersonCamera.Instance.Shake(0.2f);
        }

        void PopEyes()
        {
            foreach (var e in prying) if (e) e.Pop();
            prying.Clear();
        }

        // Racing Thoughts: while it spins, four arms of bolts spiral out of its back
        void RaceThoughts()
        {
            var atk = Attacker;
            if (racingThoughts == null || atk.Current != racingThoughts || atk.CurrentPhase != MeleeAttacker.Phase.Active || !gun) return;
            if (Time.time < nextThought) return;
            nextThought = Time.time + 0.13f;
            float spin = 360f * atk.PhaseProgress;   // the body's spin (the pose turns with it)
            Vector3 c = transform.position + Vector3.up * 1.0f;
            for (int k = 0; k < 4; k++)
            {
                Vector3 d = Quaternion.Euler(0f, transform.eulerAngles.y + spin + k * 90f, 0f) * Vector3.forward;
                gun.Straight(Bolt(0.46f), c + d * 1.6f * size, d, 6.5f, 0.28f, 14f, 0.9f, 19f, "racing thought");
            }
        }

        Vector3 InArena(Vector3 p)
        {
            Vector3 c = SpawnPosition;
            Vector3 off = p - c;
            off.y = 0f;
            if (off.magnitude > arenaRadius) p = c + off.normalized * arenaRadius + Vector3.up * (p.y - c.y);
            return p;
        }

        // ------------------------------------------------------------------ flight
        /// <summary>Restless Flight: spreads its wings and takes off, circles the player at a distance
        /// shooting bolts from its eyes, then marks the spot under them and dives onto it. The ground
        /// root slides under the body in ghost mode (nothing to bump into below it).</summary>
        sealed class Flight : Act<EnemyBrain>
        {
            enum Stage { TakeOff, Hover, Aim, Dive }
            const float TakeOffTime = 1.2f, AimTime = 1.05f, DiveTime = 0.38f;
            readonly BeastBrain m;
            Stage stage;
            float t, hoverFor, nextVolley, side, diveHeight;
            int volleys;
            Vector3 target, diveFrom;

            public Flight(string name, BeastBrain m) : base(name) => this.m = m;

            public override string Info => $"{stage} {t:0.0}s";

            protected override void Enter(EnemyBrain b)
            {
                stage = Stage.TakeOff;
                t = 0f;
                volleys = 0;
                side = Random.value < 0.5f ? -1f : 1f;
                m.Ghost = true;
                m.wantFlight = 1f;
                m.wantAltitude = m.flyHeight;
                m.Announce("불안한 비행");
                if (CombatFx.I)
                {
                    CombatFx.I.Play(ProceduralSfx.BigWhoosh, 0.9f, 0.55f);
                    for (int i = 0; i < 8; i++)
                        CombatFx.I.Dust(b.transform.position + Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward * 2.5f, 2, 1.6f);
                }
                if (ThirdPersonCamera.Instance) ThirdPersonCamera.Instance.Shake(0.25f);
            }

            protected override Status Update(EnemyBrain b, float dt)
            {
                t += dt;
                switch (stage)
                {
                    case Stage.TakeOff:
                        b.Face(b.ToPlayer, 160f, dt);
                        b.Move(Vector3.zero, dt);
                        if (t >= TakeOffTime)
                        {
                            stage = Stage.Hover;
                            t = 0f;
                            hoverFor = m.Enraged ? m.enragedHoverTime : m.hoverTime;
                            nextVolley = 0.5f;
                        }
                        break;

                    case Stage.Hover:
                    {
                        // circle the player at a distance, never leaving the room
                        Vector3 tangent = Vector3.Cross(Vector3.up, b.DirToPlayer) * side;
                        Vector3 radial = b.DirToPlayer * Mathf.Clamp((b.Dist - m.hoverDistance) * 0.6f, -1f, 1f);
                        Vector3 v = (tangent + radial).normalized * m.hoverSpeed;
                        Vector3 next = b.transform.position + v * dt;
                        if ((m.InArena(next) - next).sqrMagnitude > 1e-4f) { side = -side; v = Vector3.zero; }
                        b.Move(v * dt, dt);
                        b.Face(b.ToPlayer, 200f, dt);
                        if (t >= nextVolley)
                        {
                            volleys++;
                            m.FireVolley(m.Enraged ? 5 : 3, m.Enraged && volleys % 2 == 0);
                            nextVolley += m.volleyEvery * (m.Enraged ? 0.8f : 1f);
                        }
                        if (t >= hoverFor)
                        {
                            stage = Stage.Aim;
                            t = 0f;
                            target = m.InArena(b.Player ? b.Player.transform.position : b.transform.position);
                            m.wantAltitude = m.flyHeight + 1.3f;
                            if (CombatFx.I) CombatFx.I.Play(ProceduralSfx.Charge, 0.7f, 0.6f);
                        }
                        break;
                    }

                    case Stage.Aim:
                        if (t < AimTime * 0.65f && b.Player) target = m.InArena(b.Player.transform.position);   // then it commits
                        target.y = b.transform.position.y;
                        TelegraphView.Danger(target, BeastBody.CrashRadius * m.size, t / AimTime);
                        b.Face(target - b.transform.position, 300f, dt);
                        b.Move(Vector3.zero, dt);
                        if (t >= AimTime)
                        {
                            stage = Stage.Dive;
                            t = 0f;
                            diveFrom = b.transform.position;
                            diveHeight = m.anim ? m.anim.altitude : m.flyHeight;
                            m.altitudeDirect = true;
                            m.wantAltitude = 0f;
                            if (CombatFx.I) CombatFx.I.Play(ProceduralSfx.BigWhoosh, 1f, 0.7f);
                        }
                        break;

                    case Stage.Dive:
                    {
                        float u = Mathf.Clamp01(t / DiveTime);
                        TelegraphView.Danger(target, BeastBody.CrashRadius * m.size, 1f);
                        Vector3 p = Vector3.Lerp(diveFrom, target, u * u);
                        b.Move(p - b.transform.position, dt);
                        if (m.anim) m.anim.altitude = diveHeight * (1f - u * u);
                        if (u >= 1f) return Status.Success;
                        break;
                    }
                }
                return Status.Running;
            }

            protected override void Exit(EnemyBrain b)
            {
                m.altitudeDirect = false;
                m.wantAltitude = 0f;
                m.wantFlight = 0f;
                if (m.Ghost)
                {
                    m.Ghost = false;
                    b.Warp(b.transform.position, b.transform.rotation);
                }
            }
        }
    }
}

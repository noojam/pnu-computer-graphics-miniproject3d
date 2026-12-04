// Mirror Self, the last boss: the worry that you are not good enough, in the form of a chrome copy
// of the player. It fights the way the player does: rolls out of their swings (with invulnerable
// frames, like theirs), leaps in with their jump attack, plays their own last combo back at them
// (Echo), moves like their reflection, and its body is as loose as theirs (MirrorBodySync copies
// the player's active-ragdoll settings every frame). Everything the player has, it turns back on them:
//
//   Reflection        the player's Space Cut doesn't cut it: it takes the light in and sends the same
//                     cut straight back, with the player's own presentation (SpaceCutSkill)
//   Mirror Cut        its own Space Cut, the same skill and the same show
//   Mirror Mimicry    a pane of glass rises between them and it copies the player exactly, a beat
//                     late: their steps (mirrored), rolls, jumps and every swing
//   Mirror Dive       steps back into a pane of glass, then bursts out of the wall mirrors and runs
//                     straight across the hall into the mirror on the far side (1, 2, then 3 runs)
//   Relentless Reflection  vanishes and reappears at the player's back and flanks, slash after slash
//   Reflected Strike  as it cleaves from the front, reflections step out behind and beside the player
//                     and cleave too (1 behind; then 2 of the 3 other sides, one way out; then all three,
//                     one after another)
//   Hall of Reflections  (shattered) two reflections fight alongside it for a while (one shared bar)
//
// HP tiers: 1 above 70 %, 2 under 70 % (cracked), 3 under 40 % (Shatter: faster, shorter pacing).
//
// Behaviour tree (priority from top to bottom):
//   Engage
//   ├ Reflection     it took in the player's Space Cut -> holds the light (0.7 s), cuts it back
//   ├ Evade          queued when the player starts a swing within 3.6 m (55 %, 1.5-2.5 s apart):
//   │                roll aside, then maybe a quick counter slash
//   ├ Shatter        once, when HP drops under 40 %: blast all around, cracks glow
//   ├ Hall of Reflections  (tier 3) two free reflections    -> they hunt the player for 12 s (22-26 s)
//   ├ Mirror Dive    14 s into the fight, player > 3 m        -> 1 / 2 / 3 runs across the hall (18-22 s)
//   ├ Relentless     (tier 2+) player > 3.5 m                 -> 4 (5) blink strikes, a cleave last (14-18 s)
//   ├ Mimicry        6 s into the fight, player 3-10 m        -> copies them for 6.5 s          (20-24 s)
//   ├ Mirror Cut     (tier 2+) player 5-16 m                  -> its own Space Cut              (12-15 s)
//   ├ Reflected Strike  player 1.5-5.5 m                      -> cleave + 1/2/3 reflections     (8-11 s)
//   ├ Echo           >= 2 player attacks remembered, < 4 m    -> replays the last 3, in order   (6-8 s)
//   ├ Leap           player 5-10 m away                       -> Mirrored Leap onto them        (6-9 s)
//   ├ Roll in        player 4.5-8 m away                      -> roll at them, slash x2         (5-7 s)
//   ├ Approach       player out of reach (> 3 m)              -> run in to 2.2 m
//   ├ Pacing         (1.4-2.4 s between close attacks; x0.75 shattered)
//   │  └ Pick        weighted: combo 3, cleave 2, roll back 1
//   └ Reflect        moves as the player's reflection for 1.2-2.2 s
using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Combat.AI
{
    public class MirrorBrain : EnemyBrain, ISpaceCutAbsorber
    {
        [Header("Attacks")]
        public AttackData slash1, slash2, heavy, leap, mirrorCut, shatter;
        public AttackData reflectedCut, dash, blinkSlash;

        [Header("Roll")]
        public float rollDistance = 4.2f;
        public float rollDuration = 0.6f;
        [Range(0f, 1f)] public float iFrameStart = 0.05f, iFrameEnd = 0.75f;
        [Range(0f, 1f)] public float evadeChance = 0.55f;
        public float evadeRange = 3.6f;

        [Header("Phases")]
        [Range(0f, 1f)] public float crackedAt = 0.7f;
        [Range(0f, 1f)] public float shatterAt = 0.4f;
        public float shatteredSpeed = 1.12f;
        public float shatteredPacing = 0.75f;

        [Header("Space Cut (its own, and the player's sent back)")]
        public SpaceCutSkill spaceCut;
        public float cutDamage = 45f, reflectDamage = 55f;
        public float absorbHold = 0.7f;

        [Header("Mirror Dive")]
        public Transform[] wallMirrors = Array.Empty<Transform>();
        public float diveSpeed = 26f;
        [Tooltip("Keeps to this radius around its spawn point (the hall)")]
        public float arenaRadius = 14.5f;
        [ColorUsage(false, true)] public Color mirrorGlow = new(1.8f, 1.3f, 3.2f);

        [Header("Reflections (clones)")]
        public MirrorClone[] clones = Array.Empty<MirrorClone>();
        public float cloneDistance = 2.7f;
        public float huntTime = 12f;

        [Header("Mimicry")]
        [Tooltip("A pane of glass (a quad with the Combat/FogGate shader): the mirror it copies the player in")]
        public Renderer pane;
        public float mimicTime = 6.5f, mimicDelay = 0.3f;
        [Range(0f, 1f)] public float mimicDamage = 0.6f;

        public bool Shattered { get; private set; }
        public bool Rolling { get; private set; }
        /// <summary>Inside a mirror: invisible, can't be hit or locked on to.</summary>
        public bool Hidden { get; private set; }
        public int Tier => Shattered ? 3 : Health && Health.Hp < Health.maxHp * crackedAt ? 2 : 1;
        public bool Invulnerable => Hidden || (Rolling && rollT >= iFrameStart && rollT <= iFrameEnd);

        static readonly Color CutLight = new(0.55f, 0.85f, 1f);

        BodyAnimator anim;
        PhysicalLegs legs;
        MirrorShatter glass;
        LockOnTarget lockTarget;
        MeleeAttacker playerAttacker;
        BodyAnimator playerAnim;
        Cooldown<EnemyBrain> pacing;
        readonly List<string> echo = new();
        readonly Dictionary<AttackData, AttackData> mimicCopies = new();
        bool declared, evadeQueued, absorbQueued, reflecting, mimicking, mimicAir, diving, blinking;
        Vector3 evadeDir;
        int seenPlayerAttack = -1;
        float rollT, nextEvade, fightStart = -1f;
        Material paneMat;
        float paneAlpha, paneWant;
        Renderer[][] mirrorGlass = Array.Empty<Renderer[]>();
        MaterialPropertyBlock mpb;

        /// <summary>In the middle of one of its long patterns (no evading out of it).</summary>
        bool Committed => Hidden || mimicking || diving || blinking || reflecting || absorbQueued || (spaceCut && spaceCut.Charging);
        bool LeapAirborne => Attacker.Current == leap && Attacker.CurrentPhase == MeleeAttacker.Phase.Active;
        float FightTime => fightStart < 0f ? 0f : Time.time - fightStart;

        protected override void Awake()
        {
            base.Awake();
            anim = GetComponent<BodyAnimator>();
            legs = GetComponent<PhysicalLegs>();
            glass = GetComponent<MirrorShatter>();
            lockTarget = GetComponent<LockOnTarget>();
            Health.invulnerable = () => Invulnerable;
            Health.Died += VanishClones;
            MeleeAttacker.AnySwing += OnAnySwing;
            if (anim) anim.airborne = () => mimicking && mimicAir;
            if (legs) legs.grounded = () => !(Hidden || diving || (mimicking && mimicAir) || LeapAirborne);
            if (pane)
            {
                paneMat = pane.material;
                pane.enabled = false;
            }
        }

        void OnDestroy() => MeleeAttacker.AnySwing -= OnAnySwing;

        protected override void Start()
        {
            base.Start();
            if (Player)
            {
                playerAttacker = Player.GetComponent<MeleeAttacker>();
                playerAnim = Player.GetComponent<BodyAnimator>();
            }
            foreach (var c in clones) if (c) c.owner = this;
            // each wall mirror's glass (it glows when the Mirror Self is about to come out of it)
            mirrorGlass = new Renderer[wallMirrors.Length][];
            for (int i = 0; i < wallMirrors.Length; i++)
            {
                var list = new List<Renderer>();
                if (wallMirrors[i])
                    foreach (var r in wallMirrors[i].GetComponentsInChildren<Renderer>())
                        if (r.name.StartsWith("Glass")) list.Add(r);
                mirrorGlass[i] = list.ToArray();
                foreach (var r in list)   // the glow needs emission on (URP drops it from a black-emission material)
                    if (r.sharedMaterial && !r.sharedMaterial.IsKeywordEnabled("_EMISSION")) r.sharedMaterial.EnableKeyword("_EMISSION");
            }
        }

        bool LowHp => Health && Health.Hp < Health.maxHp * shatterAt;

        // ------------------------------------------------------------------ watching the player
        // remembers the player's swings (for Echo); only while fighting
        void OnAnySwing(MeleeAttacker a)
        {
            if (a != playerAttacker || a.Current == null || CurrentState != State.Engage || mimicking) return;
            echo.Add(a.Current.name);
            if (echo.Count > 3) echo.RemoveAt(0);   // replays at most the last three
        }

        protected override void Update()
        {
            if (CurrentState == State.Engage && fightStart < 0f) fightStart = Time.time;
            WatchForSwings();
            if (pacing != null) pacing.scale = Shattered ? shatteredPacing : 1f;
            FadePane(Time.deltaTime);
            base.Update();
        }

        // the player starts a swing close by: maybe roll out of it (not in the middle of its own attack)
        void WatchForSwings()
        {
            if (!playerAttacker || !playerAttacker.Busy || playerAttacker.AttackId == seenPlayerAttack) return;
            seenPlayerAttack = playerAttacker.AttackId;
            if (CurrentState != State.Engage || Attacker.Busy || Rolling || Committed || Dist > evadeRange || Time.time < nextEvade) return;
            if (Random.value > evadeChance) return;
            nextEvade = Time.time + Random.Range(1.5f, 2.5f);
            Vector3 side = Vector3.Cross(Vector3.up, DirToPlayer) * (Random.value < 0.5f ? -1f : 1f);
            evadeDir = (side - DirToPlayer * 0.6f).normalized;   // aside, and a little back
            evadeQueued = true;
            InterruptTree();
        }

        // ------------------------------------------------------------------ Reflection
        /// <summary>The player's Space Cut reached it (or one of its reflections): it takes the cut in.</summary>
        public bool AbsorbSpaceCut(SpaceCutSkill cut, Vector3 point)
        {
            if (Health.IsDead || Hidden || cut == spaceCut || !spaceCut) return false;
            if (absorbQueued || reflecting) return true;
            absorbQueued = true;
            Announce("반사");
            var fx = CombatFx.I;
            if (fx)
            {
                Vector3 chest = transform.position + Vector3.up * 1.2f;
                fx.Flash(chest, 4f, CutLight);
                fx.Sparks(chest, Vector3.up, 40, CutLight, 6f);
                fx.Play(ProceduralSfx.Cut, 0.9f, 1.5f);
                fx.Play(ProceduralSfx.Charge, 0.8f, 1.3f);
            }
            if (ThirdPersonCamera.Instance) ThirdPersonCamera.Instance.Shake(0.4f);
            InterruptTree();
            return true;
        }

        // ------------------------------------------------------------------ tree
        AttackData Map(string playerMove) => playerMove switch
        {
            "Slash 1" => slash1,
            "Slash 2" => slash2,
            _ => heavy,   // Heavy, Jump Slash: the overhead cleave
        };

        AttackData[] EchoChain()
        {
            var chain = new AttackData[echo.Count];
            for (int i = 0; i < echo.Count; i++) chain[i] = Map(echo[i]);
            echo.Clear();
            return chain;
        }

        protected override Node<EnemyBrain> BuildTree()
        {
            pacing = new Cooldown<EnemyBrain>("Pacing", 1.4f, 2.4f,
                new WeightedRandom<EnemyBrain>("Pick",
                    (3f, new AttackChain("Combo", () => Shattered ? new[] { slash1, slash2, slash1 } : new[] { slash1, slash2 })),
                    (2f, new AttackChain("Mirrored Cleave", () => new[] { heavy })),
                    (1f, new MirrorRoll("Roll back", this, b => -b.DirToPlayer))));

            return new Selector<EnemyBrain>("Engage",
                new Sequence<EnemyBrain>("Reflection",
                    new Condition<EnemyBrain>("took a Space Cut", b => absorbQueued),
                    new Do<EnemyBrain>("take", b => absorbQueued = false),
                    new AbsorbHold("Hold the light", this),
                    new SpaceCutAct("Reflected Space Cut", this, true)),
                new Sequence<EnemyBrain>("Evade",
                    new Condition<EnemyBrain>("player swings", b => evadeQueued),
                    new Do<EnemyBrain>("take", b => evadeQueued = false),
                    new MirrorRoll("Roll aside", this, b => evadeDir),
                    new Selector<EnemyBrain>("Counter?",
                        new Sequence<EnemyBrain>("Counter",
                            new Condition<EnemyBrain>("50%, close", b => b.Dist < 4f && Random.value < 0.5f),
                            new AttackChain("Reflected Slash", () => new[] { slash2 })),
                        new TurnToFace("Face", 540f, 10f, 0.4f))),
                new Sequence<EnemyBrain>("Shatter",
                    new Condition<EnemyBrain>("HP < 40%", b => LowHp && !declared),
                    new Do<EnemyBrain>("declare", b => EnterShattered()),
                    new AttackChain("Shatter", () => new[] { shatter })),
                new Sequence<EnemyBrain>("Hall of Reflections",
                    new Condition<EnemyBrain>("tier 3, 2 free", b => Tier >= 3 && FreeClones >= 2),
                    new Cooldown<EnemyBrain>("cd", 22f, 26f,
                        new Sequence<EnemyBrain>("Call",
                            new Do<EnemyBrain>("hunters", b => SpawnHunters()),
                            new AttackChain("Shatter", () => new[] { shatter })))),
                new Sequence<EnemyBrain>("Mirror Dive",
                    new Condition<EnemyBrain>("14 s in, > 3m", b => FightTime > 14f && b.Dist > 3f && wallMirrors.Length >= 2 && dash != null),
                    new Cooldown<EnemyBrain>("cd", 18f, 22f, new MirrorDive("Mirror Dive", this))),
                new Sequence<EnemyBrain>("Relentless",
                    new Condition<EnemyBrain>("tier 2+, > 3.5m", b => Tier >= 2 && b.Dist > 3.5f && blinkSlash != null),
                    new Cooldown<EnemyBrain>("cd", 14f, 18f, new BlinkStrikes("Relentless Reflection", this))),
                new Sequence<EnemyBrain>("Mimicry",
                    new Condition<EnemyBrain>("6 s in, 3-10m", b => FightTime > 6f && b.Dist > 3f && b.Dist < 10f && pane && playerAttacker),
                    new Cooldown<EnemyBrain>("cd", 20f, 24f, new Mimicry("Mirror Mimicry", this))),
                new Sequence<EnemyBrain>("Mirror Cut",
                    new Condition<EnemyBrain>("tier 2+, 5-16m", b => Tier >= 2 && b.Dist > 5f && b.Dist < 16f && spaceCut),
                    new Cooldown<EnemyBrain>("cd", 12f, 15f, new SpaceCutAct("Mirror Cut", this, false))),
                new Sequence<EnemyBrain>("Reflected Strike",
                    new Condition<EnemyBrain>("1.5-5.5m, a clone", b => FightTime > 3f && b.Dist > 1.5f && b.Dist < 5.5f && FreeClones > 0),
                    new Cooldown<EnemyBrain>("cd", 8f, 11f,
                        new Sequence<EnemyBrain>("Strike",
                            new Do<EnemyBrain>("reflections", b => SpawnStrikers()),
                            new AttackChain("Mirrored Cleave", () => new[] { heavy })))),
                new Sequence<EnemyBrain>("Echo",
                    new Condition<EnemyBrain>(">= 2 moves seen, < 4m", b => echo.Count >= 2 && b.Dist < 4f),
                    new Cooldown<EnemyBrain>("cd", 6f, 8f, new AttackChain("Echo", EchoChain))),
                new Sequence<EnemyBrain>("Leap",
                    new Condition<EnemyBrain>("5-10m", b => b.Dist > 5f && b.Dist < 10f),
                    new Cooldown<EnemyBrain>("cd", 6f, 9f,
                        new AttackChain("Mirrored Leap", () => new[] { leap }, aimLanding: true, landShort: 1.3f, minLeap: 2f, maxLeap: 9f))),
                new Sequence<EnemyBrain>("Roll in",
                    new Condition<EnemyBrain>("4.5-8m", b => b.Dist > 4.5f && b.Dist < 8f),
                    new Cooldown<EnemyBrain>("cd", 5f, 7f,
                        new Sequence<EnemyBrain>("Roll and slash",
                            new MirrorRoll("Roll at them", this, b => b.DirToPlayer),
                            new AttackChain("Slash x2", () => new[] { slash1, slash2 })))),
                new Sequence<EnemyBrain>("Approach",
                    new Condition<EnemyBrain>("out of reach > 3m", b => b.Dist > 3f),
                    new MoveTo("Run in", 2.2f, 4f)),
                pacing,
                new Reflect("Reflect", this, 1.2f, 2.2f));
        }

        void EnterShattered()
        {
            declared = true;
            Shattered = true;
            Attacker.speed = shatteredSpeed;
            if (pacing != null) pacing.scale = shatteredPacing;
            if (glass) glass.SetCracks(true);
        }

        protected override void OnRespawned()
        {
            declared = false;
            Shattered = false;
            Rolling = false;
            evadeQueued = absorbQueued = reflecting = mimicking = mimicAir = diving = blinking = false;
            fightStart = -1f;
            echo.Clear();
            Attacker.speed = 1f;
            if (pacing != null) pacing.scale = 1f;
            if (anim) anim.rollProgress = -1f;
            Hide(false);
            HidePane(false);
            for (int i = 0; i < mirrorGlass.Length; i++) GlowMirror(i, 0f);
            VanishClones();
        }

        // ------------------------------------------------------------------ helpers
        Vector3 InArena(Vector3 p)
        {
            Vector3 c = SpawnPosition;
            Vector3 off = p - c;
            off.y = 0f;
            if (off.magnitude > arenaRadius) p = c + off.normalized * arenaRadius + Vector3.up * (p.y - c.y);
            return p;
        }

        /// <summary>Into a mirror (invisible, untouchable) or back out.</summary>
        void Hide(bool hide)
        {
            if (Hidden == hide) return;
            Hidden = hide;
            if (glass) glass.SetVisible(!hide, Shattered);
            if (lockTarget) lockTarget.targetable = !hide && !Health.IsDead;
            var fx = CombatFx.I;
            if (fx)
            {
                Vector3 chest = transform.position + Vector3.up * 1.1f;
                fx.Flash(chest, 2.6f, new Color(1.6f, 1.2f, 2.6f));
                fx.Sparks(chest, Vector3.up, 18, new Color(1f, 0.8f, 1.6f), 5f);
                fx.Play(ProceduralSfx.Cut, 0.45f, hide ? 1.8f : 1.5f);
            }
        }

        void Snapped()
        {
            if (anim) anim.Snap();
            if (legs) legs.Snap();
        }

        void GlowMirror(int i, float amount)
        {
            if (i < 0 || i >= mirrorGlass.Length) return;
            mpb ??= new MaterialPropertyBlock();
            foreach (var r in mirrorGlass[i])
            {
                if (!r) continue;
                r.GetPropertyBlock(mpb);
                mpb.SetColor("_EmissionColor", mirrorGlow * amount);
                r.SetPropertyBlock(mpb);
            }
        }

        Vector3 MirrorFront(int i)
        {
            var m = wallMirrors[i];
            Vector3 p = m.position + m.forward * 0.8f;
            p.y = SpawnPosition.y;
            return p;
        }

        void ShowPane(Vector3 centre, Vector3 facing, float width, float height)
        {
            if (!pane) return;
            facing.y = 0f;
            pane.transform.SetPositionAndRotation(centre, Quaternion.LookRotation(facing.sqrMagnitude > 1e-4f ? facing : Vector3.forward));
            pane.transform.localScale = new Vector3(width, height, 1f);
            paneWant = 1f;
            if (CombatFx.I) CombatFx.I.Play(ProceduralSfx.Charge, 0.5f, 1.6f);
        }

        void HidePane(bool burst)
        {
            if (!pane) return;
            paneWant = 0f;
            if (!burst || !pane.enabled || !CombatFx.I) return;
            var t = pane.transform;
            for (int i = -2; i <= 2; i++)
                CombatFx.I.Sparks(t.position + t.right * (i * t.localScale.x * 0.2f), t.forward, 8, new Color(1f, 0.8f, 1.6f), 4f);
            CombatFx.I.Play(ProceduralSfx.Cut, 0.6f, 1.7f);
        }

        void FadePane(float dt)
        {
            if (!pane || !paneMat) return;
            paneAlpha = Mathf.MoveTowards(paneAlpha, paneWant, dt * 3f);
            pane.enabled = paneAlpha > 0.01f;
            paneMat.SetFloat("_Alpha", paneAlpha * 0.42f);   // see-through: the copy behind it must read
        }

        // ------------------------------------------------------------------ reflections
        int FreeClones
        {
            get
            {
                int n = 0;
                foreach (var c in clones) if (c && !c.Busy) n++;
                return n;
            }
        }

        MirrorClone FreeClone()
        {
            foreach (var c in clones) if (c && !c.Busy) return c;
            return null;
        }

        void VanishClones()
        {
            foreach (var c in clones) if (c) c.Vanish();
        }

        // Reflected Strike: as it cleaves from the front, reflections step out round the player and cleave
        void SpawnStrikers()
        {
            if (!Player || heavy == null) return;
            Announce("반사 일격");
            Vector3 p = Player.transform.position;
            Vector3 toMe = -DirToPlayer;
            var angles = new List<float> { 90f, 180f, -90f };
            int tier = Tier;
            if (tier == 1) angles = new List<float> { 180f };                     // one behind
            else if (tier == 2) angles.RemoveAt(Random.Range(0, angles.Count));   // two of three: one way out
            for (int i = 0; i < angles.Count; i++)
            {
                var c = FreeClone();
                if (!c) break;
                Vector3 at = InArena(p + Quaternion.Euler(0f, angles[i], 0f) * toMe * cloneDistance);
                at.y = p.y;
                c.Strike(at, heavy, tier >= 3 ? 0.3f * (i + 1) : 0.05f);   // tier 3: one after another
            }
        }

        // Hall of Reflections: two reflections fight next to it for a while
        void SpawnHunters()
        {
            if (!Player) return;
            Announce("반영의 회랑");
            Vector3 p = Player.transform.position;
            float a0 = Random.Range(0f, 360f);
            for (int i = 0; i < 2; i++)
            {
                var c = FreeClone();
                if (!c) break;
                Vector3 at = InArena(p + Quaternion.Euler(0f, a0 + i * 140f, 0f) * Vector3.forward * 5f);
                at.y = p.y;
                c.Hunt(at, huntTime);
            }
        }

        AttackData MimicCopy(AttackData src)
        {
            if (src == null) return null;
            if (!mimicCopies.TryGetValue(src, out var c))
            {
                c = src.Clone();
                c.damage *= mimicDamage;
                c.trackUntil = 0f;
                mimicCopies[src] = c;
            }
            return c;
        }

        // ------------------------------------------------------------------ actions
        /// <summary>A dodge roll like the player's: turns into the direction at once, covers the
        /// distance on an ease-out curve, invulnerable for most of it.</summary>
        sealed class MirrorRoll : Act<EnemyBrain>
        {
            readonly MirrorBrain m;
            readonly Func<EnemyBrain, Vector3> direction;
            Vector3 dir;
            float t;

            public MirrorRoll(string name, MirrorBrain m, Func<EnemyBrain, Vector3> direction) : base(name)
            {
                this.m = m; this.direction = direction;
            }

            public override string Info => $"{t:0.00}";

            protected override void Enter(EnemyBrain b)
            {
                dir = direction(b);
                dir.y = 0f;
                dir = dir.sqrMagnitude > 1e-4f ? dir.normalized : -b.transform.forward;
                b.transform.rotation = Quaternion.LookRotation(dir);
                t = 0f;
                m.rollT = 0f;
                m.Rolling = true;
                if (CombatFx.I) CombatFx.I.Play(ProceduralSfx.Dodge, 0.5f, 0.9f);
            }

            protected override Status Update(EnemyBrain b, float dt)
            {
                float t0 = t;
                t = Mathf.Min(1f, t + dt / m.rollDuration);
                float step = m.rollDistance * (EaseOut(t) - EaseOut(t0));
                float toward = Vector3.Dot(dir, b.DirToPlayer);            // rolling at the player: stop short of them
                if (toward > 0.3f) step = Mathf.Min(step, Mathf.Max(0f, (b.Dist - 1.5f) / toward));
                b.Move(dir * step, dt);
                m.rollT = t;
                if (m.anim) m.anim.rollProgress = t;
                return t >= 1f ? Status.Success : Status.Running;
            }

            protected override void Exit(EnemyBrain b)
            {
                m.Rolling = false;
                if (m.anim) m.anim.rollProgress = -1f;
            }

            static float EaseOut(float x) => 1f - (1f - x) * (1f - x);
        }

        /// <summary>Moves as the player's reflection in a mirror standing between them: sideways the
        /// same way, in when they come in, back when they back off (v' = v - 2 (v.n) n, n from the
        /// player to the mirror self). Keeps between 2.4 and 6 m; drifts sideways if the player stands still.</summary>
        sealed class Reflect : Act<EnemyBrain>
        {
            readonly MirrorBrain m;
            readonly float minTime, maxTime;
            float t, duration, drift;

            public Reflect(string name, MirrorBrain m, float minTime, float maxTime) : base(name)
            {
                this.m = m; this.minTime = minTime; this.maxTime = maxTime;
            }

            public override string Info => $"{duration - t:0.0}s";

            protected override void Enter(EnemyBrain b)
            {
                t = 0f;
                duration = Random.Range(minTime, maxTime);
                drift = Random.value < 0.5f ? -1f : 1f;
            }

            protected override Status Update(EnemyBrain b, float dt)
            {
                t += dt;
                if (t >= duration) return Status.Success;
                Vector3 n = -b.DirToPlayer;                       // player -> mirror self
                Vector3 v = b.PlayerVelocity;
                Vector3 r = v - 2f * Vector3.Dot(v, n) * n;       // the reflection's velocity
                if (r.magnitude < 0.4f) r = Vector3.Cross(Vector3.up, n) * (drift * b.walkSpeed * 0.6f);
                float radial = Vector3.Dot(r, n);                  // + = away from the player
                if ((b.Dist < 2.4f && radial < 0f) || (b.Dist > 6f && radial > 0f)) r -= radial * n;
                if (b.Dist < 2.0f) r += n * (b.walkSpeed * (2.0f - b.Dist));   // too close: give ground
                r = Vector3.ClampMagnitude(r, b.jogSpeed);
                b.Face(b.ToPlayer, b.turnSpeed, dt);
                b.Move(r * dt, dt);
                return Status.Running;
            }
        }

        /// <summary>Reflection, part 1: it has taken the player's cut in and holds the light a moment.</summary>
        sealed class AbsorbHold : Act<EnemyBrain>
        {
            readonly MirrorBrain m;
            float t;

            public AbsorbHold(string name, MirrorBrain m) : base(name) => this.m = m;

            protected override void Enter(EnemyBrain b)
            {
                t = 0f;
                m.reflecting = true;
            }

            protected override Status Update(EnemyBrain b, float dt)
            {
                t += dt;
                b.Face(b.ToPlayer, 720f, dt);
                b.Move(Vector3.zero, dt);
                if (CombatFx.I) CombatFx.I.Gather(b.transform.position + Vector3.up * 1.2f, 4, CutLight, 1.8f, 0.3f);
                return t >= m.absorbHold ? Status.Success : Status.Running;
            }

            protected override void Exit(EnemyBrain b) => m.reflecting = false;
        }

        /// <summary>The Space Cut, played through the player's own skill component: the same charge,
        /// the same frozen moment and split screen, the same cut racing to the horizon.</summary>
        sealed class SpaceCutAct : Act<EnemyBrain>
        {
            readonly MirrorBrain m;
            readonly bool reflected;
            bool started;

            public SpaceCutAct(string name, MirrorBrain m, bool reflected) : base(name)
            {
                this.m = m; this.reflected = reflected;
            }

            protected override void Enter(EnemyBrain b)
            {
                started = false;
                var s = m.spaceCut;
                if (!s) return;
                s.attack = reflected && m.reflectedCut != null ? m.reflectedCut : m.mirrorCut;
                s.damage = reflected ? m.reflectDamage : m.cutDamage;
                started = s.TryStart(true);
                m.reflecting = reflected && started;
                if (started) m.Announce(reflected ? "되돌린 공간 베기" : "거울 베기");
            }

            protected override Status Update(EnemyBrain b, float dt)
            {
                if (!started) return Status.Failure;
                var atk = b.Attacker;
                var a = atk.Current;
                float lunge = atk.Tick(dt);
                if (a != null && atk.CurrentPhase == MeleeAttacker.Phase.Windup && atk.PhaseTime < a.windup * a.trackUntil)
                    b.Face(b.ToPlayer, reflected ? 600f : b.trackSpeed, dt);
                b.Move(b.transform.forward * Mathf.Min(lunge, Mathf.Max(0f, b.Dist - 1.2f)), dt);
                return atk.Busy ? Status.Running : Status.Success;   // the cut itself travels on its own
            }

            protected override void Exit(EnemyBrain b)
            {
                if (b.Attacker.Busy) b.Attacker.Cancel();
                m.reflecting = false;
            }
        }

        /// <summary>Mirror Mimicry: a pane of glass rises halfway between them and the Mirror Self becomes
        /// the player's reflection in it, a beat late: their position and facing mirrored in the pane,
        /// their rolls (with the i-frames), their jumps and every swing (the player's own attack data, a
        /// little weaker). Walk up to the glass and you meet yourself.</summary>
        sealed class Mimicry : Act<EnemyBrain>
        {
            struct Sample
            {
                public float time, roll;
                public Vector3 pos;
                public Quaternion rot;
                public bool air;
            }

            readonly MirrorBrain m;
            readonly List<Sample> history = new();
            readonly Queue<(float at, AttackData attack)> pending = new();
            Vector3 point, normal;
            float t;
            int seen;

            public Mimicry(string name, MirrorBrain m) : base(name) => this.m = m;

            public override string Info => $"{t:0.0}s";

            protected override void Enter(EnemyBrain b)
            {
                t = 0f;
                history.Clear();
                pending.Clear();
                var p = b.Player.transform.position;
                normal = b.DirToPlayer;                                  // the pane faces the player
                point = (p + b.transform.position) * 0.5f;
                point.y = p.y;
                seen = m.playerAttacker.AttackId;
                m.mimicking = true;
                m.Ghost = true;
                b.Attacker.Cancel();
                b.Attacker.speed = m.playerAttacker.speed;
                m.ShowPane(point + Vector3.up * 2.1f, normal, 8f, 4.4f);
                m.Announce("거울 흉내");
            }

            protected override Status Update(EnemyBrain b, float dt)
            {
                t += dt;
                var player = b.Player;
                if (!player) return Status.Failure;
                history.Add(new Sample
                {
                    time = Time.time, pos = player.transform.position, rot = player.transform.rotation,
                    roll = m.playerAnim ? m.playerAnim.rollProgress : -1f, air = !player.IsGrounded,
                });
                var pa = m.playerAttacker;
                if (pa.AttackId != seen)
                {
                    seen = pa.AttackId;
                    if (pa.Busy) pending.Enqueue((Time.time + m.mimicDelay, m.MimicCopy(pa.Current)));
                }

                // the player a beat ago, mirrored in the pane
                float when = Time.time - m.mimicDelay;
                while (history.Count > 1 && history[1].time <= when) history.RemoveAt(0);
                var s = history[0];
                Vector3 pos = s.pos - 2f * Vector3.Dot(s.pos - point, normal) * normal;
                pos = m.InArena(pos);
                Vector3 f = s.rot * Vector3.forward;
                f.y = 0f;
                Vector3 rf = f - 2f * Vector3.Dot(f, normal) * normal;
                b.Move(pos - b.transform.position, dt);
                if (rf.sqrMagnitude > 1e-4f) b.transform.rotation = Quaternion.LookRotation(rf);
                m.mimicAir = s.air;
                m.Rolling = s.roll >= 0f;
                m.rollT = s.roll;
                if (m.anim) m.anim.rollProgress = s.roll;

                if (pending.Count > 0 && Time.time >= pending.Peek().at)
                {
                    var a = pending.Dequeue().attack;
                    if (a != null) b.Attacker.Begin(a);
                }
                b.Attacker.Tick(dt);

                bool over = t >= m.mimicTime && !b.Attacker.Busy && pending.Count == 0;
                return over || t >= m.mimicTime + 2f ? Status.Success : Status.Running;
            }

            protected override void Exit(EnemyBrain b)
            {
                m.mimicking = false;
                m.mimicAir = false;
                m.Rolling = false;
                if (m.anim) m.anim.rollProgress = -1f;
                if (b.Attacker.Busy) b.Attacker.Cancel();
                b.Attacker.speed = m.Shattered ? m.shatteredSpeed : 1f;
                m.Ghost = false;
                b.Warp(m.InArena(b.transform.position), b.transform.rotation);
                m.HidePane(true);
            }
        }

        /// <summary>Mirror Dive: steps back into a pane of glass and is gone. A wall mirror lights up and a
        /// lane is drawn across the hall: it bursts out and runs straight through, into the mirror on
        /// the far side. Each run is picked to pass close to the player. Then it steps out of the last one.</summary>
        sealed class MirrorDive : Act<EnemyBrain>
        {
            enum Stage { StepIn, Inside, Aim, Run, StepOut }
            readonly MirrorBrain m;
            Stage stage;
            float t, length;
            int runs, done, from = -1, to = -1;
            Vector3 a, z, dir;

            public MirrorDive(string name, MirrorBrain m) : base(name) => this.m = m;

            public override string Info => $"{stage} {done}/{runs}";

            protected override void Enter(EnemyBrain b)
            {
                stage = Stage.StepIn;
                t = 0f;
                done = 0;
                from = to = -1;
                runs = m.Tier;
                m.diving = true;
                m.Ghost = true;
                m.Announce("거울 속으로");
                Vector3 back = -b.transform.forward;
                m.ShowPane(b.transform.position + back * 0.9f + Vector3.up * 1.3f, b.transform.forward, 2.2f, 2.8f);
            }

            protected override Status Update(EnemyBrain b, float dt)
            {
                t += dt;
                switch (stage)
                {
                    case Stage.StepIn:
                        b.Face(b.ToPlayer, 360f, dt);
                        if (t > 0.25f) b.Move(-b.transform.forward * (2.6f * dt), dt);
                        if (t >= 0.6f)
                        {
                            m.Hide(true);
                            m.HidePane(true);
                            Next(Stage.Inside);
                        }
                        break;

                    case Stage.Inside:
                        if (t >= (done == 0 ? 0.35f : 0.15f))
                        {
                            PickRun(b);
                            Next(Stage.Aim);
                        }
                        break;

                    case Stage.Aim:
                    {
                        float aim = done == 0 ? 0.95f : 0.7f;
                        float u = Mathf.Clamp01(t / aim);
                        TelegraphView.Lane(a, z, 1.8f, u);
                        m.GlowMirror(from, 0.3f + 0.9f * u);
                        m.GlowMirror(to, 0.3f);
                        if (u >= 1f)
                        {
                            b.Warp(a, Quaternion.LookRotation(dir));
                            m.Snapped();
                            m.Hide(false);
                            m.dash.active = length / m.diveSpeed;
                            b.Attacker.Begin(m.dash);
                            if (CombatFx.I) CombatFx.I.Play(ProceduralSfx.BigWhoosh, 1f, 1.1f);
                            Next(Stage.Run);
                        }
                        break;
                    }

                    case Stage.Run:
                    {
                        b.Attacker.Tick(dt);
                        float s = Mathf.Min(t * m.diveSpeed, length);
                        TelegraphView.Lane(a, z, 1.8f, 1f);
                        b.Move(a + dir * s - b.transform.position, dt);
                        if (s >= length)
                        {
                            done++;
                            b.Attacker.Cancel();
                            m.GlowMirror(from, 0f);
                            m.Hide(true);
                            if (done < runs) { from = to; Next(Stage.Inside); }
                            else
                            {
                                // steps out of the mirror it ran into
                                Vector3 face = m.SpawnPosition - z;
                                face.y = 0f;
                                b.Warp(z, Quaternion.LookRotation(face.sqrMagnitude > 1e-4f ? face : -dir));
                                m.Snapped();
                                m.Hide(false);
                                Next(Stage.StepOut);
                            }
                        }
                        break;
                    }

                    case Stage.StepOut:
                        m.GlowMirror(to, Mathf.Clamp01(1f - t / 0.4f) * 0.6f);
                        b.Move(b.transform.forward * (2.4f * dt), dt);
                        if (t >= 0.45f) return Status.Success;
                        break;
                }
                return Status.Running;
            }

            void Next(Stage s)
            {
                stage = s;
                t = 0f;
            }

            // a run between two mirrors well apart, passing close to the player (not from where it just was)
            void PickRun(EnemyBrain b)
            {
                Vector3 p = b.Player ? b.Player.transform.position : m.SpawnPosition;
                Vector3 c = m.SpawnPosition;
                var options = new List<(float d, int i, int j)>();
                for (int i = 0; i < m.wallMirrors.Length; i++)
                {
                    if (i == from || !m.wallMirrors[i]) continue;
                    for (int j = 0; j < m.wallMirrors.Length; j++)
                    {
                        if (j == i || !m.wallMirrors[j]) continue;
                        Vector3 pi = m.MirrorFront(i), pj = m.MirrorFront(j);
                        if (Vector3.Angle(pi - c, pj - c) < 110f) continue;   // across the hall, not along a wall
                        options.Add((DistToSegment(p, pi, pj), i, j));
                    }
                }
                if (options.Count == 0) { from = 0; to = m.wallMirrors.Length - 1; }
                else
                {
                    options.Sort((x, y) => x.d.CompareTo(y.d));
                    var pick = options[Random.Range(0, Mathf.Min(3, options.Count))];
                    from = pick.i;
                    to = pick.j;
                }
                a = m.MirrorFront(from);
                z = m.MirrorFront(to);
                Vector3 d = z - a;
                d.y = 0f;
                length = d.magnitude;
                dir = length > 1e-3f ? d / length : Vector3.forward;
                if (CombatFx.I) CombatFx.I.Play(ProceduralSfx.Charge, 0.6f, 1.5f);
            }

            static float DistToSegment(Vector3 p, Vector3 a, Vector3 b)
            {
                p.y = a.y = b.y = 0f;
                Vector3 ab = b - a;
                float u = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(1e-4f, ab.sqrMagnitude));
                return Vector3.Distance(p, a + ab * u);
            }

            protected override void Exit(EnemyBrain b)
            {
                m.diving = false;
                if (b.Attacker.Busy) b.Attacker.Cancel();
                m.Hide(false);
                m.HidePane(false);
                for (int i = 0; i < m.mirrorGlass.Length; i++) m.GlowMirror(i, 0f);
                m.Ghost = false;
                b.Warp(m.InArena(b.transform.position), b.transform.rotation);
                m.Snapped();
            }
        }

        /// <summary>Relentless Reflection: gone in a flash of glass, back at the player's back or flank
        /// with a quick slash, gone again before it finishes... four (five) times, a cleave to end.</summary>
        sealed class BlinkStrikes : Act<EnemyBrain>
        {
            readonly MirrorBrain m;
            int count, done;
            float t;
            bool striking;

            public BlinkStrikes(string name, MirrorBrain m) : base(name) => this.m = m;

            public override string Info => $"{done}/{count}";

            protected override void Enter(EnemyBrain b)
            {
                count = m.Tier >= 3 ? 5 : 4;
                done = 0;
                m.blinking = true;
                m.Announce("멈추지 않는 그림자");
                Vanish();
            }

            void Vanish()
            {
                m.Hide(true);
                m.Ghost = true;   // nothing left standing where it was
                striking = false;
                t = 0f;
            }

            protected override Status Update(EnemyBrain b, float dt)
            {
                t += dt;
                if (!striking)
                {
                    b.Move(Vector3.zero, dt);
                    if (t >= (done == 0 ? 0.35f : 0.18f)) Reappear(b);
                    return Status.Running;
                }
                var atk = b.Attacker;
                var a = atk.Current;
                float lunge = atk.Tick(dt);
                if (a != null && atk.CurrentPhase == MeleeAttacker.Phase.Windup && atk.PhaseTime < a.windup * a.trackUntil)
                    b.Face(b.ToPlayer, 540f, dt);
                b.Move(b.transform.forward * Mathf.Min(lunge, Mathf.Max(0f, b.Dist - 1.0f)), dt);
                if (done >= count) return atk.Busy ? Status.Running : Status.Success;
                if (!atk.Busy || atk.CanCancel)
                {
                    atk.Cancel();
                    Vanish();
                }
                return Status.Running;
            }

            // behind first, then the flanks, alternating sides
            void Reappear(EnemyBrain b)
            {
                var player = b.Player;
                if (!player) return;
                Vector3 p = player.transform.position;
                Vector3 pf = player.transform.forward;
                pf.y = 0f;
                if (pf.sqrMagnitude < 1e-4f) pf = -b.DirToPlayer;
                float angle = done == 0 ? 180f : (done % 2 == 0 ? 1f : -1f) * Random.Range(95f, 150f);
                Vector3 at = m.InArena(p + Quaternion.Euler(0f, angle, 0f) * pf.normalized * 2.4f);
                at.y = p.y;
                Vector3 face = p - at;
                face.y = 0f;
                m.Ghost = false;
                b.Warp(at, Quaternion.LookRotation(face.sqrMagnitude > 1e-4f ? face : pf));
                m.Snapped();
                m.Hide(false);
                done++;
                b.Attacker.Begin(done >= count ? m.heavy : m.blinkSlash);
                striking = true;
                t = 0f;
            }

            protected override void Exit(EnemyBrain b)
            {
                m.blinking = false;
                if (b.Attacker.Busy) b.Attacker.Cancel();
                m.Hide(false);
                if (m.Ghost)
                {
                    m.Ghost = false;
                    b.Warp(b.transform.position, b.transform.rotation);
                }
            }
        }
    }
}

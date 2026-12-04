// Shared part of every boss: a finite state machine on top, a behaviour tree inside Engage.
// Each boss (KnightBrain, BeastBrain) only supplies its tree and attacks.
//
//   Idle ──player within noticeRange──> Engage ──poise broken──> Stagger ──staggerTime──> Engage
//     ^                                   │  (behaviour tree picks the pattern every frame)
//     └────── player dead / too far ──────┘
//   any ──HP 0──> Dead ──respawnDelay──> Idle (back at the spawn point)
//
// Poise: every landed hit adds impact x poisePerImpact; reaching maxPoise interrupts whatever the
// enemy does (even mid-attack) and staggers it. Poise drains after a few seconds without hits.
using System.Collections.Generic;
using UnityEngine;

namespace Combat.AI
{
    [RequireComponent(typeof(CharacterController), typeof(Health), typeof(MeleeAttacker))]
    public abstract class EnemyBrain : MonoBehaviour, IEnemySide
    {
        public enum State { Idle, Engage, Stagger, Dead }

        public static readonly List<EnemyBrain> All = new();

        public string displayName = "Boss";

        [Header("Senses")]
        public float noticeRange = 12f;
        public float giveUpRange = 25f;

        [Header("Movement")]
        public float walkSpeed = 1.7f;      // strafing / prowling
        public float jogSpeed = 3.4f;       // approaching
        public float chargeSpeed = 7.5f;
        public float turnSpeed = 300f;      // deg/s
        public float trackSpeed = 150f;     // deg/s while winding up an attack
        public float gravity = 20f;
        [Tooltip("An attack's forward step stops this far from the player")]
        public float lungeStopDistance = 1.1f;

        [Header("Poise / stagger")]
        public float maxPoise = 80f;
        public float poisePerImpact = 25f;
        public float poiseRegenDelay = 3f;
        public float poiseRegenPerSecond = 40f;
        public float staggerTime = 1.3f;
        public float staggerPush = 0.7f;    // metres knocked back

        [Header("Respawn")]
        public float respawnDelay = 5f;
        [Tooltip("Comes back after respawnDelay when killed (off for a boss-room boss: it stays down).")]
        public bool respawns = true;

        [Header("Boss room")]
        [Tooltip("Stays idle, whatever the distance, until Wake() (the boss room starts the fight).")]
        public bool dormant;

        public State CurrentState { get; private set; } = State.Idle;
        public float StateTime { get; private set; }
        public float Poise { get; private set; }
        public string TreePath { get; private set; } = "";
        public Health Health { get; private set; }
        public MeleeAttacker Attacker { get; private set; }
        public PlayerController Player { get; private set; }
        /// <summary>0..1 how far into the stagger recoil (read by the animators).</summary>
        public float StaggerWeight => CurrentState == State.Stagger ? StaggerCurve(StateTime / staggerTime) : 0f;

        /// <summary>Flat vector to the player and its length.</summary>
        public Vector3 ToPlayer { get; private set; }
        public float Dist { get; private set; }
        public Vector3 DirToPlayer => Dist > 1e-4f ? ToPlayer / Dist : transform.forward;
        public bool PlayerAttacking => Player &&
            (Player.CurrentState == PlayerController.State.Attack || Player.CurrentState == PlayerController.State.JumpAttack);
        /// <summary>The player's smoothed horizontal velocity (for leading shots).</summary>
        public Vector3 PlayerVelocity { get; private set; }
        /// <summary>Angle between facing and the player (0 = straight ahead, 180 = right behind).</summary>
        public float AngleToPlayer => Vector3.Angle(transform.forward, ToPlayer);

        protected CharacterController cc;
        BodyAnimator humanoidAnim;
        LockOnTarget lockTarget;
        Node<EnemyBrain> tree;
        Vector3 spawnPos;
        Quaternion spawnRot;
        float verticalSpeed, lastPoiseHit = -99f;
        Vector3 staggerDir, lastPlayerPos;
        bool movedThisFrame, ghost;

        /// <summary>Flying / passing through things: the controller is off, Move slides the root
        /// directly (no gravity, no collisions).</summary>
        public bool Ghost
        {
            get => ghost;
            set
            {
                ghost = value;
                if (cc) cc.enabled = !value;
                verticalSpeed = 0f;
            }
        }

        public bool Grounded => cc && cc.enabled && cc.isGrounded;

        /// <summary>Launch upwards at speed m/s (a jump); gravity brings it back down.</summary>
        public void Jump(float speed) => verticalSpeed = speed;

        /// <summary>Name of the pattern it just started, shown under its health bar for a moment.</summary>
        public string Callout { get; private set; } = "";
        public float CalloutTime { get; private set; } = -99f;
        public void Announce(string text)
        {
            Callout = text;
            CalloutTime = Time.time;
        }

        /// <summary>The behaviour tree that runs while engaged.</summary>
        protected abstract Node<EnemyBrain> BuildTree();

        protected virtual void Awake()
        {
            cc = GetComponent<CharacterController>();
            Health = GetComponent<Health>();
            Attacker = GetComponent<MeleeAttacker>();
            humanoidAnim = GetComponent<BodyAnimator>();
            lockTarget = GetComponent<LockOnTarget>();
            spawnPos = transform.position;
            spawnRot = transform.rotation;
            Health.Hit += OnHit;
            Health.Died += OnDied;
            tree = BuildTree();
        }

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        protected virtual void Start() => Player = FindFirstObjectByType<PlayerController>();

        protected virtual void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            StateTime += dt;
            movedThisFrame = false;
            if (transform.position.y < PlayerController.FallDeathY) Warp(spawnPos, spawnRot);   // fell off the world: back to its room

            if (Player)
            {
                Vector3 to = Player.transform.position - transform.position;
                to.y = 0f;
                ToPlayer = to;
                Dist = to.magnitude;
                Vector3 v = (Player.transform.position - lastPlayerPos) / dt;
                v.y = 0f;
                if (v.magnitude < 30f) PlayerVelocity = Vector3.Lerp(PlayerVelocity, v, 1f - Mathf.Exp(-8f * dt));
                lastPlayerPos = Player.transform.position;
            }

            if (Time.time - lastPoiseHit > poiseRegenDelay)
                Poise = Mathf.MoveTowards(Poise, 0f, poiseRegenPerSecond * dt);

            bool playerGone = !Player || Player.CurrentState == PlayerController.State.Dead;
            switch (CurrentState)
            {
                case State.Idle:
                    if (!dormant && !playerGone && Dist < noticeRange) Enter(State.Engage);
                    break;

                case State.Engage:
                    if (playerGone || Dist > giveUpRange) { Enter(State.Idle); break; }
                    tree.Tick(this, dt);
                    TreePath = Node<EnemyBrain>.Path(tree);
                    break;

                case State.Stagger:
                    // knocked back fast at first, then stands there open
                    float push = staggerPush * (EaseOut(Mathf.Clamp01(StateTime / 0.3f)) - EaseOut(Mathf.Clamp01((StateTime - dt) / 0.3f)));
                    Move(staggerDir * push, dt);
                    if (StateTime >= staggerTime) Enter(State.Engage);
                    break;

                case State.Dead:
                    if (respawns && StateTime >= respawnDelay) Respawn();
                    break;
            }

            if (!movedThisFrame) Move(Vector3.zero, dt);   // gravity
            if (humanoidAnim) humanoidAnim.staggerWeight = StaggerWeight;
        }

        void Enter(State s)
        {
            if (CurrentState == State.Engage) tree.Abort(this);   // cancels a running attack or move
            Attacker.Cancel();
            CurrentState = s;
            StateTime = 0f;
            TreePath = s == State.Engage ? "" : s.ToString();
        }

        void OnHit(HitInfo hit)
        {
            Poise += hit.impact * poisePerImpact;
            lastPoiseHit = Time.time;
            if (CurrentState == State.Dead || Poise < maxPoise) return;
            Poise = 0f;
            staggerDir = new Vector3(hit.direction.x, 0f, hit.direction.z);
            if (staggerDir.sqrMagnitude < 1e-4f) staggerDir = -transform.forward;
            staggerDir.Normalize();
            if (Player) staggerDir = (staggerDir - DirToPlayer).normalized;   // mostly away from the player
            Enter(State.Stagger);
        }

        void OnDied()
        {
            Enter(State.Dead);
            if (lockTarget) lockTarget.targetable = false;
        }

        void Respawn()
        {
            ghost = false;
            cc.enabled = false;
            transform.SetPositionAndRotation(spawnPos, spawnRot);
            cc.enabled = true;
            Poise = 0f;
            Health.Revive();
            if (lockTarget) lockTarget.targetable = true;
            OnRespawned();
            Enter(State.Idle);
        }

        /// <summary>Where it stood when the scene started (the middle of its room).</summary>
        public Vector3 SpawnPosition => spawnPos;

        /// <summary>Move somewhere else at once (a teleport), keeping the controller consistent.</summary>
        public void Warp(Vector3 position, Quaternion rotation)
        {
            cc.enabled = false;
            transform.SetPositionAndRotation(position, rotation);
            cc.enabled = !ghost;
            verticalSpeed = 0f;
        }

        /// <summary>Boss room: the fog gate closed behind the player, fight anywhere inside the walls.</summary>
        public void Wake()
        {
            dormant = false;
            noticeRange = Mathf.Max(noticeRange, 80f);
            giveUpRange = Mathf.Max(giveUpRange, 80f);
        }

        /// <summary>Boss room: the player died, put the boss back at full HP on its spawn point, asleep.</summary>
        public void ResetFight()
        {
            Respawn();
            dormant = true;
        }

        /// <summary>Drop whatever the behaviour tree is running (it starts again from the top next frame).</summary>
        protected void InterruptTree()
        {
            if (CurrentState != State.Engage) return;
            tree.Abort(this);
            Attacker.Cancel();
        }

        /// <summary>Reset per-fight state (phase flags and the like).</summary>
        protected virtual void OnRespawned() { }

        // ------------------------------------------------------------------ used by the actions
        /// <summary>Move by a horizontal offset this frame (gravity added), blocked by the world and the player.</summary>
        public void Move(Vector3 horizontal, float dt)
        {
            movedThisFrame = true;
            if (ghost) { transform.position += horizontal; return; }
            if (!cc.enabled) return;   // ragdolled
            if (cc.isGrounded && verticalSpeed < 0f) verticalSpeed = -2f;
            verticalSpeed -= gravity * dt;
            cc.Move(horizontal + Vector3.up * (verticalSpeed * dt));
        }

        public void Face(Vector3 dir, float degPerSec, float dt)
        {
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-6f) return;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), degPerSec * dt);
        }

        static float EaseOut(float t) => 1f - (1f - t) * (1f - t);

        // 0 -> 1 quickly as the hit lands, holds, then eases back while recovering
        static float StaggerCurve(float t) => Mathf.SmoothStep(0f, 1f, t / 0.15f) * (1f - Mathf.SmoothStep(0f, 1f, (t - 0.6f) / 0.4f));
    }
}

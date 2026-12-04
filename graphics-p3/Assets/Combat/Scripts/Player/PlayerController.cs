// Player actions: walk, run (stamina), dodge roll (stamina, invulnerability frames),
// jump, light (LMB) and heavy (RMB) melee attacks, hit-stun, and death.
// Directions are relative to the camera. While locked on, the player keeps facing the target and
// strafes, except when running or rolling (then it faces where it goes, like the genre does).
//
//   Move ──roll──> Roll ──end──> Move
//   Move ──attack─> Attack ──(after cancelAfter in recovery) attack──> next combo hit
//                          └─(after cancelAfter) roll──> Roll,  end of recovery ──> Move
//   Airborne ──landing──> Move
//   Hit ──> Hurt (knocked back, can't act) ──> Move or Airborne
//   any  ──HP 0──> Dead ──reviveDelay──> Move
//
// Presses are buffered (roll and jump 0.25 s, attack 0.5 s) so a press slightly before an action can start
// still comes out; when several are waiting, the latest press wins.
// LMB = light attack, RMB = heavy attack (no attacks in the air).
using UnityEngine;

namespace Combat
{
    [RequireComponent(typeof(CharacterController), typeof(Health), typeof(MeleeAttacker))]
    public class PlayerController : MonoBehaviour
    {
        public enum State { Move, Roll, Attack, Hurt, Skill, Dead, Airborne, JumpAttack }

        [Header("Links")]
        public ThirdPersonCamera cam;
        public LockOnSystem lockOn;
        public BodyAnimator anim;

        [Header("Move")]
        public float walkSpeed = 3.0f;
        public float runSpeed = 6.0f;
        public float acceleration = 25f;      // m/s^2 towards the wanted velocity
        public float turnSpeed = 720f;        // deg/s when facing the move direction
        public float lockTurnSpeed = 540f;    // deg/s when facing the lock-on target
        public float gravity = 20f;

        /// <summary>Below this height the player has fallen off the world and dies (enemies are put back).</summary>
        public const float FallDeathY = -10f;
        /// <summary>The last death was a fall (the HUD says so).</summary>
        public bool FellOff { get; private set; }

        [Header("Jump")]
        [Min(0.1f)] public float jumpHeight = 1.2f;
        [Min(0f)] public float airAcceleration = 12f;
        [Min(0f)] public float jumpAttackFallSpeed = 7.5f;
        [Min(0f)] public float jumpBuffer = 0.25f;   // seconds a jump press is remembered (pressed while hurt / landing)
        public AttackData jumpAttack = AttackLibrary.PlayerJumpAttack();

        [Header("Roll")]
        public float rollDistance = 4.8f;
        public float rollDuration = 0.55f;   // 4.8 m in 0.55 s
        [Range(0, 1)] public float iFrameStart = 0.05f;   // normalised roll time
        [Range(0, 1)] public float iFrameEnd = 0.75f;   // ~0.39 s of i-frames
        public float rollCost = 20f;
        public float rollBuffer = 0.25f;      // seconds a roll press is remembered

        [Header("Attack")]
        public AttackData[] combo = System.Array.Empty<AttackData>();        // light attacks (LMB tap)
        public AttackData[] heavyCombo = System.Array.Empty<AttackData>();   // heavy attacks (LMB hold / RMB)
        public float attackBuffer = 0.5f;
        public float attackTurnSpeed = 360f;  // steering during the windup

        [Header("Hit reaction")]
        public float hurtTime = 0.35f;        // can't act for hurtTime + hurtPerImpact x impact
        public float hurtPerImpact = 0.1f;
        public float knockback = 0.35f;       // metres per impact

        [Header("Stamina")]
        public float maxStamina = 150f;
        public float runCostPerSecond = 14f;
        public float regenPerSecond = 45f;
        public float regenDelay = 0.6f;
        public float runResumeStamina = 15f;  // after running dry, run again only above this

        [Header("Death")]
        public float reviveDelay = 3f;

        public State CurrentState { get; private set; } = State.Move;
        public float Stamina { get; private set; }
        public bool IsRunning { get; private set; }
        public bool IsGrounded => cc && cc.enabled && cc.isGrounded;
        public int ComboIndex { get; private set; } = -1;
        public bool HeavyChain { get; private set; }
        /// <summary>True during the roll's invulnerability window; Health asks this on every hit.</summary>
        public bool IsInvulnerable => (CurrentState == State.Roll && rollT >= iFrameStart && rollT <= iFrameEnd) || CurrentState == State.Skill;
        public Vector3 Velocity => velocity;
        public Health Health => health;
        public MeleeAttacker Attacker => attacker;
        /// <summary>Set by a scene script (walking through a fog gate): replaces the move input, and
        /// jump / roll / attack / skill input is ignored while it is set.</summary>
        public Vector3? ScriptedMove { get; set; }

        CharacterController cc;
        Health health;
        MeleeAttacker attacker;
        Vector3 velocity;            // horizontal
        float verticalSpeed;
        float sinceStaminaUse = 99f;
        bool exhausted;
        float rollPressedAt = -99f, attackPressedAt = -99f, heavyPressedAt = -99f, skillPressedAt = -99f, jumpPressedAt = -99f;
        SpaceCutSkill skill;
        float rollT, deadFor;
        Vector3 rollDir;
        float hurtT, hurtFor, hurtPush;
        Vector3 hurtDir;

        void Awake()
        {
            cc = GetComponent<CharacterController>();
            health = GetComponent<Health>();
            attacker = GetComponent<MeleeAttacker>();
            Stamina = maxStamina;
            health.invulnerable = () => IsInvulnerable;
            health.Hit += OnHurt;
            health.Died += OnDied;
            skill = GetComponent<SpaceCutSkill>();
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (CurrentState != State.Dead && transform.position.y < FallDeathY)
            {
                FellOff = true;
                health.Kill();
            }

            bool scripted = ScriptedMove.HasValue;
            if (!scripted && CombatInput.JumpPressed) jumpPressedAt = Time.time;
            if (!scripted && CurrentState == State.Move && IsGrounded && JumpWaiting) StartJump();
            bool attackPressed = !scripted && CombatInput.AttackPressed;
            if (!scripted && CurrentState != State.Airborne && CurrentState != State.JumpAttack && IsGrounded)
                ReadAttackButtons(attackPressed);
            if (!scripted && CombatInput.SkillPressed) skillPressedAt = Time.time;
            if (!scripted && CombatInput.RollPressed) rollPressedAt = Time.time;
            Vector3 wish = scripted ? ScriptedMove.Value : WishDirection();

            switch (CurrentState)
            {
                case State.Move: UpdateMove(wish, dt); break;
                case State.Airborne: UpdateAirborne(wish, dt); break;
                case State.JumpAttack: UpdateJumpAttack(wish, dt); break;
                case State.Roll: UpdateRoll(dt); break;
                case State.Attack: UpdateAttack(wish, dt); break;
                case State.Hurt: UpdateHurt(dt); break;
                case State.Skill: UpdateSkill(dt); break;
                case State.Dead: UpdateDead(dt); break;
            }

            UpdateStamina(dt);
            if (anim) anim.rollProgress = CurrentState == State.Roll ? rollT : -1f;
        }

        // LMB -> light attack, RMB -> heavy attack
        void ReadAttackButtons(bool attackPressed)
        {
            if (attackPressed) attackPressedAt = Time.time;
            if (CombatInput.HeavyPressed) heavyPressedAt = Time.time;
        }

        // input -> world direction on the ground, relative to the camera yaw
        Vector3 WishDirection()
        {
            Vector2 m = CombatInput.Move;
            float yaw = cam ? cam.Yaw : transform.eulerAngles.y;
            return Quaternion.Euler(0f, yaw, 0f) * new Vector3(m.x, 0f, m.y);
        }

        bool Locked => lockOn && lockOn.IsLocked;

        // start a buffered roll / light / heavy attack if one is waiting (the latest press wins)
        bool TryStartAction(Vector3 wish)
        {
            if (skill && Time.time - skillPressedAt <= rollBuffer && StartSkill()) return true;   // needs Focus, not stamina
            if (Stamina <= 0f) return false;
            float now = Time.time, latest = float.MinValue;
            int pick = 0;
            if (now - rollPressedAt <= rollBuffer && rollPressedAt > latest) { latest = rollPressedAt; pick = 1; }
            if (now - attackPressedAt <= attackBuffer && combo.Length > 0 && attackPressedAt > latest) { latest = attackPressedAt; pick = 2; }
            if (now - heavyPressedAt <= attackBuffer && heavyCombo.Length > 0 && heavyPressedAt > latest) { pick = 3; }
            switch (pick)
            {
                case 1: StartRoll(wish); return true;
                case 2: StartAttack(false, wish); return true;
                case 3: StartAttack(true, wish); return true;
                default: return false;
            }
        }

        // ------------------------------------------------------------------ Move
        void UpdateMove(Vector3 wish, float dt)
        {
            if (IsGrounded && TryStartAction(wish)) return;

            bool moving = wish.sqrMagnitude > 0.01f;
            if (exhausted && Stamina >= runResumeStamina) exhausted = false;
            IsRunning = moving && CombatInput.RunHeld && !ScriptedMove.HasValue && !exhausted && Stamina > 0f;

            Vector3 wanted = wish * (IsRunning ? runSpeed : walkSpeed);
            velocity = Vector3.MoveTowards(velocity, wanted, acceleration * dt);

            if (Locked && !IsRunning) FaceTowards(lockOn.Current.Position - transform.position, lockTurnSpeed, dt);
            else if (moving) FaceTowards(wish, turnSpeed, dt);

            Translate(velocity * dt, dt);
            if (!IsGrounded)
            {
                IsRunning = false;
                CurrentState = State.Airborne;
            }
        }

        // ------------------------------------------------------------------ Jump
        // a jump press is still waiting, and no roll / attack was pressed after it (the latest press wins)
        bool JumpWaiting => Time.time - jumpPressedAt <= jumpBuffer &&
                            jumpPressedAt >= Mathf.Max(rollPressedAt, Mathf.Max(attackPressedAt, heavyPressedAt));

        void StartJump()
        {
            jumpPressedAt = -99f;
            verticalSpeed = Mathf.Sqrt(2f * gravity * jumpHeight);
            IsRunning = false;
            attackPressedAt = heavyPressedAt = -99f;
            CurrentState = State.Airborne;
        }

        void UpdateAirborne(Vector3 wish, float dt)
        {
            // Carry takeoff momentum, with steering in the air.
            if (wish.sqrMagnitude > 0.01f)
                velocity = Vector3.MoveTowards(velocity, wish * Mathf.Max(walkSpeed, velocity.magnitude), airAcceleration * dt);
            if (Locked) FaceTowards(lockOn.Current.Position - transform.position, lockTurnSpeed, dt);
            else if (wish.sqrMagnitude > 0.01f) FaceTowards(wish, turnSpeed, dt);
            Translate(velocity * dt, dt);
            if (IsGrounded) CurrentState = State.Move;
        }

        void UpdateJumpAttack(Vector3 wish, float dt)
        {
            bool windingUp = attacker.CurrentPhase == MeleeAttacker.Phase.Windup;
            float lunge = attacker.Tick(dt);
            if (windingUp && attacker.CurrentPhase != MeleeAttacker.Phase.Windup && !IsGrounded)
                verticalSpeed = Mathf.Min(verticalSpeed, -jumpAttackFallSpeed);

            velocity = Vector3.MoveTowards(velocity, Vector3.zero, acceleration * dt);
            Translate(velocity * dt + transform.forward * lunge, dt);

            if (!IsGrounded) return;
            if (attacker.CanCancel && TryStartAction(wish)) return;
            if (!attacker.Busy) CurrentState = State.Move;
        }

        // ------------------------------------------------------------------ Roll
        void StartRoll(Vector3 wish)
        {
            rollPressedAt = -99f;
            attacker.Cancel();
            rollDir = wish.sqrMagnitude > 0.01f ? wish.normalized : transform.forward;
            transform.rotation = Quaternion.LookRotation(rollDir);   // turn into the roll at once
            Spend(rollCost);
            rollT = 0f;
            IsRunning = false;
            ComboIndex = -1;
            CurrentState = State.Roll;
        }

        void UpdateRoll(float dt)
        {
            float t0 = rollT;
            rollT = Mathf.Min(1f, rollT + dt / rollDuration);
            // distance covered follows an ease-out curve: fast start, slows into the recovery
            float step = rollDistance * (EaseOut(rollT) - EaseOut(t0));
            velocity = rollDir * (step / dt);
            Translate(rollDir * step, dt);

            if (rollT >= 1f)
            {
                CurrentState = IsGrounded ? State.Move : State.Airborne;
                velocity = rollDir * walkSpeed * 0.5f;
            }
        }

        static float EaseOut(float t) => 1f - (1f - t) * (1f - t);

        // ------------------------------------------------------------------ Attack
        void StartAttack(bool heavy, Vector3 wish)
        {
            var set = heavy ? heavyCombo : combo;
            if (heavy) heavyPressedAt = -99f; else attackPressedAt = -99f;
            // continue the chain of the same kind; switching kind starts that chain from its first hit
            bool chaining = CurrentState == State.Attack && heavy == HeavyChain;
            ComboIndex = chaining ? (ComboIndex + 1) % set.Length : 0;
            HeavyChain = heavy;
            var a = set[ComboIndex];
            Spend(a.staminaCost);
            IsRunning = false;
            velocity = Vector3.zero;
            // aim at once: the target if locked, else the stick direction, else straight ahead
            if (Locked) SnapFacing(lockOn.Current.Position - transform.position);
            else if (wish.sqrMagnitude > 0.01f) SnapFacing(wish);
            attacker.Begin(a);
            CurrentState = State.Attack;
        }

        void UpdateAttack(Vector3 wish, float dt)
        {
            float lunge = attacker.Tick(dt);
            if (attacker.CurrentPhase == MeleeAttacker.Phase.Windup)
            {
                if (Locked) FaceTowards(lockOn.Current.Position - transform.position, attackTurnSpeed, dt);
                else if (wish.sqrMagnitude > 0.01f) FaceTowards(wish, attackTurnSpeed * 0.5f, dt);
            }
            velocity = transform.forward * (lunge / dt);
            Translate(transform.forward * lunge, dt);

            if (IsGrounded && attacker.CanCancel && TryStartAction(wish)) return;
            if (!attacker.Busy)
            {
                CurrentState = IsGrounded ? State.Move : State.Airborne;
                ComboIndex = -1;
                velocity = Vector3.zero;
            }
        }

        // ------------------------------------------------------------------ Skill
        bool StartSkill()
        {
            if (!skill.TryStart()) return false;
            skillPressedAt = -99f;
            IsRunning = false;
            ComboIndex = -1;
            velocity = Vector3.zero;
            // cut towards the locked target, otherwise straight where the camera looks
            if (Locked) SnapFacing(lockOn.Current.Position - transform.position);
            else if (cam) transform.rotation = Quaternion.Euler(0f, cam.Yaw, 0f);
            CurrentState = State.Skill;
            return true;
        }

        void UpdateSkill(float dt)
        {
            float lunge = attacker.Tick(dt);
            Translate(transform.forward * lunge, dt);
            velocity = Vector3.zero;
            if (skill.PlayerFree) CurrentState = IsGrounded ? State.Move : State.Airborne;
        }

        // ------------------------------------------------------------------ Hurt
        void OnHurt(HitInfo hit)
        {
            if (CurrentState == State.Dead) return;
            attacker.Cancel();
            IsRunning = false;
            ComboIndex = -1;
            hurtT = 0f;
            hurtFor = hurtTime + hurtPerImpact * hit.impact;
            hurtPush = knockback * hit.impact;
            // pushed along the blade's motion, and away from the attacker
            Vector3 away = hit.attacker ? transform.position - hit.attacker.transform.position : -transform.forward;
            hurtDir = new Vector3(hit.direction.x, 0f, hit.direction.z) + new Vector3(away.x, 0f, away.z).normalized;
            hurtDir = hurtDir.sqrMagnitude > 1e-4f ? hurtDir.normalized : -transform.forward;
            CurrentState = State.Hurt;
        }

        void UpdateHurt(float dt)
        {
            float t0 = hurtT;
            hurtT += dt;
            float step = hurtPush * (EaseOut(Mathf.Clamp01(hurtT / 0.25f)) - EaseOut(Mathf.Clamp01(t0 / 0.25f)));
            velocity = hurtDir * (step / dt);
            Translate(hurtDir * step, dt);
            if (hurtT >= hurtFor)
            {
                CurrentState = IsGrounded ? State.Move : State.Airborne;
                velocity = Vector3.zero;
            }
        }

        // ------------------------------------------------------------------ Dead
        void OnDied()
        {
            attacker.Cancel();
            CurrentState = State.Dead;
            IsRunning = false;
            ComboIndex = -1;
            velocity = Vector3.zero;
            verticalSpeed = 0f;
            deadFor = 0f;
            if (transform.position.y >= FallDeathY) FellOff = false;
            if (lockOn) lockOn.Release();
        }

        void UpdateDead(float dt)
        {
            if (!FellOff) Translate(Vector3.zero, dt);   // a fall stops where it died (the camera stays above)
            if ((deadFor += dt) < reviveDelay) return;
            FellOff = false;
            health.Revive();
            Stamina = maxStamina;
            CurrentState = State.Move;
        }

        /// <summary>Put the player somewhere else at once (respawn point, boss room entrance).</summary>
        public void Teleport(Vector3 position, Quaternion rotation)
        {
            bool was = cc.enabled;
            cc.enabled = false;
            transform.SetPositionAndRotation(position, rotation);
            cc.enabled = was;
            velocity = Vector3.zero;
            verticalSpeed = 0f;
            if (lockOn) lockOn.Release();
            if (cam) cam.Snap();
        }

        // ------------------------------------------------------------------ helpers
        void FaceTowards(Vector3 dir, float degPerSec, float dt)
        {
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-6f) return;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), degPerSec * dt);
        }

        void SnapFacing(Vector3 dir)
        {
            dir.y = 0f;
            if (dir.sqrMagnitude > 1e-6f) transform.rotation = Quaternion.LookRotation(dir);
        }

        void Translate(Vector3 horizontal, float dt)
        {
            if (!cc.enabled) return;   // ragdolled
            if (cc.isGrounded && verticalSpeed < 0f) verticalSpeed = -2f;   // keep pressed to the ground
            verticalSpeed -= gravity * dt;
            CollisionFlags collisions = cc.Move(horizontal + Vector3.up * (verticalSpeed * dt));
            if ((collisions & CollisionFlags.Above) != 0 && verticalSpeed > 0f) verticalSpeed = 0f;
        }

        void Spend(float amount)
        {
            Stamina = Mathf.Max(0f, Stamina - amount);
            sinceStaminaUse = 0f;
            if (Stamina <= 0f) exhausted = true;
        }

        void UpdateStamina(float dt)
        {
            if (IsRunning) Spend(runCostPerSecond * dt);
            else if (CurrentState == State.Move)
            {
                sinceStaminaUse += dt;
                if (sinceStaminaUse >= regenDelay) Stamina = Mathf.Min(maxStamina, Stamina + regenPerSecond * dt);
            }
        }
    }
}

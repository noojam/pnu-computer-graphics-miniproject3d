// Leaf actions of the enemy behaviour tree. Each runs over several frames and returns Running
// until it is done; Exit() runs both when it finishes and when the tree aborts it.
using System;
using UnityEngine;

namespace Combat.AI
{
    /// <summary>Play one or more attacks back to back (a combo chains at each attack's cancel point).
    /// With aimLanding, the attack's forward step is aimed so it lands on the player (a leap):
    /// the distance follows the player until the step begins, then it is committed.</summary>
    public sealed class AttackChain : Act<EnemyBrain>
    {
        readonly Func<AttackData[]> chain;
        readonly bool aimLanding;
        readonly float landShort, minLeap, maxLeap;
        readonly Action<EnemyBrain, AttackData> onActive;
        AttackData[] current;
        int index, firedId = -1;

        /// <param name="onActive">called once per attack as it fires (spawn a bomb, open a crack, ...)</param>
        public AttackChain(string name, Func<AttackData[]> chain, bool aimLanding = false,
                           float landShort = 0f, float minLeap = 2f, float maxLeap = 11f,
                           Action<EnemyBrain, AttackData> onActive = null) : base(name)
        {
            this.chain = chain; this.aimLanding = aimLanding;
            this.landShort = landShort; this.minLeap = minLeap; this.maxLeap = maxLeap;
            this.onActive = onActive;
        }

        public override string Info => current == null ? null :
            current.Length > 1 ? $"{index + 1}/{current.Length} {phaseText}" : phaseText;

        string phaseText = "";

        protected override void Enter(EnemyBrain b)
        {
            current = chain();
            index = 0;
            if (current != null && current.Length > 0 && current[0] != null) b.Attacker.Begin(current[0]);
        }

        protected override Status Update(EnemyBrain b, float dt)
        {
            if (current == null || current.Length == 0 || current[0] == null) return Status.Failure;
            var atk = b.Attacker;
            float lunge = atk.Tick(dt);
            phaseText = atk.CurrentPhase.ToString();
            if (atk.CurrentPhase == MeleeAttacker.Phase.Windup)
            {
                if (atk.PhaseTime < atk.Current.windup * atk.Current.trackUntil)
                    b.Face(b.ToPlayer, b.trackSpeed, dt);   // track during (most of) the windup only
                // a leap keeps re-aiming its landing until the jump starts
                if (aimLanding && atk.SetLunge(Mathf.Clamp(b.Dist - landShort * b.transform.lossyScale.x, minLeap, maxLeap)))
                    atk.TargetPoint = b.transform.position + b.transform.forward * atk.LungeDistance;
            }
            // step in with the swing, but stop short of walking through the player (a leap may land on them)
            if (!aimLanding) lunge = Mathf.Min(lunge, Mathf.Max(0f, b.Dist - b.lungeStopDistance));
            b.Move(b.transform.forward * lunge, dt);
            // fired (Active, or Recovery if a long frame skipped the active phase)
            if (onActive != null && atk.Busy && atk.CurrentPhase >= MeleeAttacker.Phase.Active && atk.AttackId != firedId)
            {
                firedId = atk.AttackId;
                onActive(b, atk.Current);
            }

            if (atk.CanCancel && atk.Busy && index < current.Length - 1 && current[index + 1] != null)
            {
                index++;
                atk.Begin(current[index]);
                return Status.Running;
            }
            return atk.Busy ? Status.Running : Status.Success;
        }

        protected override void Exit(EnemyBrain b)
        {
            if (b.Attacker.Busy) b.Attacker.Cancel();   // aborted mid-swing
            current = null;
        }
    }

    /// <summary>Walk towards the player until within stopDistance (or timeout).</summary>
    public sealed class MoveTo : Act<EnemyBrain>
    {
        readonly float stopDistance, timeout;
        float t;

        public MoveTo(string name, float stopDistance, float timeout) : base(name)
        {
            this.stopDistance = stopDistance; this.timeout = timeout;
        }

        public override string Info => $"{t:0.0}s";

        protected override void Enter(EnemyBrain b) => t = 0f;

        protected override Status Update(EnemyBrain b, float dt)
        {
            t += dt;
            if (b.Dist <= stopDistance || t >= timeout) return Status.Success;
            b.Face(b.ToPlayer, b.turnSpeed, dt);
            b.Move(b.DirToPlayer * (b.jogSpeed * dt), dt);
            return Status.Running;
        }
    }

    /// <summary>Sprint at the player; fails if it cannot close in within the time limit.</summary>
    public sealed class ChargeIn : Act<EnemyBrain>
    {
        readonly float stopDistance, timeout;
        float t;

        public ChargeIn(string name, float stopDistance, float timeout) : base(name)
        {
            this.stopDistance = stopDistance; this.timeout = timeout;
        }

        protected override void Enter(EnemyBrain b) => t = 0f;

        protected override Status Update(EnemyBrain b, float dt)
        {
            t += dt;
            if (b.Dist <= stopDistance) return Status.Success;
            if (t >= timeout) return Status.Failure;
            b.Face(b.ToPlayer, 720f, dt);
            float speed = b.chargeSpeed * Mathf.SmoothStep(0.3f, 1f, t / 0.3f);   // quick wind-up into the sprint
            b.Move(b.DirToPlayer * (speed * dt), dt);
            return Status.Running;
        }
    }

    /// <summary>Circle around the player at keepDistance, facing them, for a random time.</summary>
    public sealed class Strafe : Act<EnemyBrain>
    {
        readonly float minTime, maxTime, keepDistance;
        float t, duration, side;

        public Strafe(string name, float minTime, float maxTime, float keepDistance) : base(name)
        {
            this.minTime = minTime; this.maxTime = maxTime; this.keepDistance = keepDistance;
        }

        public override string Info => $"{(side > 0 ? "right" : "left")} {duration - t:0.0}s";

        protected override void Enter(EnemyBrain b)
        {
            t = 0f;
            duration = UnityEngine.Random.Range(minTime, maxTime);
            side = UnityEngine.Random.value < 0.5f ? -1f : 1f;
        }

        protected override Status Update(EnemyBrain b, float dt)
        {
            t += dt;
            if (t >= duration || b.Dist > keepDistance + 1.6f) return Status.Success;
            Vector3 dir = b.DirToPlayer;
            Vector3 tangent = Vector3.Cross(Vector3.up, dir) * side;              // sideways around the player
            Vector3 radial = dir * Mathf.Clamp((b.Dist - keepDistance) * 1.5f, -1f, 1f);   // hold the distance
            Vector3 v = (tangent + radial).normalized * b.walkSpeed;
            b.Face(b.ToPlayer, b.turnSpeed, dt);
            b.Move(v * dt, dt);
            return Status.Running;
        }
    }

    /// <summary>Hop backwards away from the player, still facing them.</summary>
    public sealed class Backstep : Act<EnemyBrain>
    {
        readonly float distance, duration;
        float t;

        public Backstep(string name, float distance, float duration) : base(name)
        {
            this.distance = distance; this.duration = duration;
        }

        protected override void Enter(EnemyBrain b) => t = 0f;

        protected override Status Update(EnemyBrain b, float dt)
        {
            float t0 = t;
            t = Mathf.Min(1f, t + dt / duration);
            float step = distance * (EaseOut(t) - EaseOut(t0));
            b.Face(b.ToPlayer, b.turnSpeed, dt);
            b.Move(-b.DirToPlayer * step, dt);
            return t >= 1f ? Status.Success : Status.Running;
        }

        static float EaseOut(float x) => 1f - (1f - x) * (1f - x);
    }

    /// <summary>Turn on the spot to face the player (fast), done when within tolerance degrees.</summary>
    public sealed class TurnToFace : Act<EnemyBrain>
    {
        readonly float degPerSec, tolerance, timeout;
        float t;

        public TurnToFace(string name, float degPerSec, float tolerance = 12f, float timeout = 1.5f) : base(name)
        {
            this.degPerSec = degPerSec; this.tolerance = tolerance; this.timeout = timeout;
        }

        protected override void Enter(EnemyBrain b) => t = 0f;

        protected override Status Update(EnemyBrain b, float dt)
        {
            t += dt;
            b.Face(b.ToPlayer, degPerSec, dt);
            b.Move(Vector3.zero, dt);
            return b.AngleToPlayer <= tolerance || t >= timeout ? Status.Success : Status.Running;
        }
    }
}

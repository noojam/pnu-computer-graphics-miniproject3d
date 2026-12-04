// Procedural animation for the four-legged monster.
//
//   gait     trot with diagonal pairs (front-left + hind-right, then front-right + hind-left);
//            phase advances with distance / stride, legs swing along the travel direction
//   head     neck and head turn to look at the player (limited, smoothed)
//   tail     a travelling sine wave down the four segments, plus lag when the body turns
//   attacks  windup blends to the attack's raised BeastPose (and holds it), the active phase
//            interpolates raised -> follow (plus a jump arc for leaps), recovery blends back
//   flinch   damped springs on the body and the head, kicked by each hit
//   stagger / death   blended in on top as whole-body poses (falls onto its side when it dies)
//   flight   (set by the brain) altitude lifts the whole body, flight blends in a pose with the legs
//            tucked up and stops the gait; BeastWings spreads and flaps the wings by the same weight
using UnityEngine;

namespace Combat
{
    [RequireComponent(typeof(BeastRig))]
    public class BeastAnimator : MonoBehaviour
    {
        public float walkSpeedRef = 2.2f, runSpeedRef = 9f;

        /// <summary>Metres the body flies above the ground (set by the brain).</summary>
        [HideInInspector] public float altitude;
        /// <summary>0..1 flying pose and wings (set by the brain).</summary>
        [HideInInspector] public float flight;

        [Header("Flinch springs")]
        public float flinchStiffness = 90f;
        [Range(0.05f, 1.5f)] public float flinchDamping = 0.4f;
        public float bodyFlinch = 0.5f;   // rad/s per unit of impact
        public float headFlinch = 2.0f;

        static readonly BeastPose StaggerPose = new()
        {
            bodyRoll = -12f, bodyLift = -0.35f, bodyPitch = -6f, neckPitch = -30f, neckYaw = -25f, jaw = 30f,
            pawOutL = 20f, pawOutR = 20f, tailLift = -20f,
        };
        static readonly BeastPose DeadPose = new()
        {
            bodyRoll = 80f, bodyLift = -0.05f, neckPitch = -15f, neckYaw = 20f, jaw = 35f,
            pawL = 25f, pawR = 25f, tailLift = -20f, tailYaw = 25f,
        };
        static readonly BeastPose FlyPose = new()
        {
            bodyPitch = 6f, pawL = -40f, pawR = -40f, neckPitch = 12f, tailLift = -12f, jaw = 12f,
        };
        static readonly Vector3 HindHips = new(0f, -0.2f, -1.15f);

        BeastRig rig;
        MeleeAttacker attacker;
        Health health;
        AI.EnemyBrain brain;
        Vector3 lastPos;
        float lastYaw, yawRate;
        Vector3 moveDir = Vector3.forward;
        float speed, move, runBlend, phase, deadBlend;
        BeastPose action, from;
        int seenAttack = -1;
        Vector2 look;
        Vector3 bodyTheta, bodyOmega, headTheta, headOmega;
        readonly Quaternion[] q = new Quaternion[BeastRig.Count];

        static readonly Vector3 Fwd = Vector3.forward, Back = Vector3.back;

        void Start()
        {
            rig = GetComponent<BeastRig>();
            attacker = GetComponent<MeleeAttacker>();
            health = GetComponent<Health>();
            brain = GetComponent<AI.EnemyBrain>();
            lastPos = transform.position;
            lastYaw = transform.eulerAngles.y;
            if (health) health.Hit += OnHit;
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f || rig == null) return;
            float t = Time.time;

            // ---- how did the root move / turn this frame?
            Vector3 v = (transform.position - lastPos) / dt;
            lastPos = transform.position;
            v.y = 0f;
            float s = v.magnitude;
            speed = Mathf.Lerp(speed, s, 1f - Mathf.Exp(-10f * dt));
            if (s > 0.3f)
            {
                Vector3 local = Quaternion.Inverse(transform.rotation) * v;
                local.y = 0f;
                moveDir = Vector3.Slerp(moveDir, local.normalized, 1f - Mathf.Exp(-10f * dt));
            }
            float yaw = transform.eulerAngles.y;
            yawRate = Mathf.Lerp(yawRate, Mathf.DeltaAngle(lastYaw, yaw) / dt, 1f - Mathf.Exp(-8f * dt));
            lastYaw = yaw;
            move = Mathf.MoveTowards(move, Mathf.Clamp01(speed / 1.0f), dt * 4f);
            runBlend = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(walkSpeedRef, runSpeedRef, speed));
            float stride = Mathf.Lerp(3.2f, 7f, runBlend);
            phase = Mathf.Repeat(phase + speed * dt / stride * 2f * Mathf.PI, 2f * Mathf.PI);

            // ---- action pose: attack, or settle back to standing
            float leapLift = 0f;
            if (attacker && attacker.Busy && attacker.Current is BeastAttackData a)
            {
                float u = attacker.PhaseProgress;
                if (attacker.AttackId != seenAttack) { seenAttack = attacker.AttackId; from = action; }
                switch (attacker.CurrentPhase)
                {
                    case MeleeAttacker.Phase.Windup:
                        action = BeastPose.Lerp(from, a.beastRaised, Mathf.SmoothStep(0f, 1f, u / a.raiseTime));
                        break;
                    case MeleeAttacker.Phase.Active:
                        action = BeastPose.Lerp(a.beastRaised, a.beastFollow, Mathf.SmoothStep(0f, 1f, u));
                        leapLift = a.leapHeight * Mathf.Sin(Mathf.PI * u);
                        break;
                    default:
                        var rest = new BeastPose { spin = Mathf.Round(a.beastFollow.spin / 360f) * 360f };   // don't unwind a full spin
                        action = BeastPose.Lerp(a.beastFollow, rest, Mathf.SmoothStep(0f, 1f, u));
                        break;
                }
            }
            else
            {
                action.spin -= Mathf.Round(action.spin / 360f) * 360f;   // a full turn looks the same as none
                action = BeastPose.Lerp(action, default, 1f - Mathf.Exp(-6f * dt));
            }

            // ---- stagger and death on top
            float sw = brain ? brain.StaggerWeight : 0f;
            var pose = BeastPose.Lerp(action, FlyPose, flight * (attacker && attacker.Busy ? 0.5f : 1f));
            pose = BeastPose.Lerp(pose, StaggerPose, sw);
            deadBlend = Mathf.MoveTowards(deadBlend, health && health.IsDead ? 1f : 0f, dt / 0.9f);
            pose = BeastPose.Lerp(pose, DeadPose, Mathf.SmoothStep(0f, 1f, deadBlend));

            // ---- look at the player
            float lookW = (1f - sw) * (1f - deadBlend);
            Vector2 want = Vector2.zero;
            if (brain && brain.Player)
            {
                Vector3 to = Quaternion.Inverse(transform.rotation) * (brain.Player.transform.position + Vector3.up * 1.2f - rig[BeastPart.Head].position);
                want = new Vector2(Mathf.Clamp(Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, -55f, 55f),
                                   Mathf.Clamp(Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg, -25f, 25f));
                if (attacker && attacker.Busy) want *= 0.4f;
            }
            look = Vector2.Lerp(look, want * lookW, 1f - Mathf.Exp(-5f * dt));

            // ---- flinch springs
            Spring(ref bodyTheta, ref bodyOmega, dt, 15f);
            Spring(ref headTheta, ref headOmega, dt, 35f);

            Compose(pose, t, leapLift);
        }

        void Compose(in BeastPose p, float t, float leapLift)
        {
            float sinP = Mathf.Sin(phase), cosP = Mathf.Cos(phase);
            float mv = move * (1f - flight);   // no gait while flying
            float legA = Mathf.Lerp(20f, 38f, runBlend) * mv;
            float knee = Mathf.Lerp(30f, 75f, runBlend) * mv;
            Vector3 d = moveDir.sqrMagnitude > 0.01f ? moveDir.normalized : Fwd;
            Quaternion hindCounter = Quaternion.AngleAxis(p.bodyPitch, Vector3.right);   // hind legs stay planted when rearing

            // diagonal pairs: front-left with hind-right (phase), front-right with hind-left (phase + pi)
            q[(int)BeastPart.FrontUpperL] = Swing(d, legA * sinP) * Swing(Fwd, p.pawL) * Swing(Vector3.left, p.pawOutL);
            q[(int)BeastPart.FrontLowerL] = Swing(Back, knee * Mathf.Max(0f, cosP) + 0.5f * Mathf.Max(0f, p.pawL));
            q[(int)BeastPart.FrontUpperR] = Swing(d, -legA * sinP) * Swing(Fwd, p.pawR) * Swing(Vector3.right, p.pawOutR);
            q[(int)BeastPart.FrontLowerR] = Swing(Back, knee * Mathf.Max(0f, -cosP) + 0.5f * Mathf.Max(0f, p.pawR));
            q[(int)BeastPart.HindUpperL] = hindCounter * Swing(d, -legA * sinP);
            q[(int)BeastPart.HindLowerL] = Swing(Back, knee * Mathf.Max(0f, -cosP));
            q[(int)BeastPart.HindUpperR] = hindCounter * Swing(d, legA * sinP);
            q[(int)BeastPart.HindLowerR] = Swing(Back, knee * Mathf.Max(0f, cosP));

            // torso breathes; neck and head share the pitch / turn
            q[(int)BeastPart.Torso] = Quaternion.AngleAxis(Mathf.Sin(t * 1.3f) * 1.2f, Vector3.right);
            float neckYaw = p.neckYaw + look.x, neckPitch = p.neckPitch + look.y;
            q[(int)BeastPart.Neck] = Quaternion.AngleAxis(neckYaw * 0.6f, Vector3.up) * Quaternion.AngleAxis(-neckPitch * 0.6f, Vector3.right);
            q[(int)BeastPart.Head] = Quaternion.AngleAxis(neckYaw * 0.4f, Vector3.up) * Quaternion.AngleAxis(-neckPitch * 0.4f, Vector3.right) * Rot(headTheta);
            q[(int)BeastPart.Jaw] = Quaternion.AngleAxis(p.jaw + 3f + 3f * Mathf.Sin(t * 1.3f), Vector3.right);

            // tail: travelling wave, swings out when the body turns
            float lag = Mathf.Clamp(-yawRate * 0.05f, -14f, 14f);
            for (int i = 0; i < 4; i++)
            {
                float wave = 6f * (1f + mv + 2f * flight) * Mathf.Sin(t * (1.7f + 2f * flight) - i * 0.8f);
                q[(int)BeastPart.Tail0 + i] = Quaternion.AngleAxis(-(p.tailYaw / 4f + wave + lag), Vector3.up)
                                            * Quaternion.AngleAxis(p.tailLift / 4f, Vector3.right);
            }

            // whole body: turn / spin, rear up about the hind hips, lean / fall onto a side
            Quaternion pivotRot = Quaternion.AngleAxis(p.bodyYaw + p.spin, Vector3.up)
                                * Quaternion.AngleAxis(-p.bodyPitch, Vector3.right)
                                * Quaternion.AngleAxis(-p.bodyRoll, Vector3.forward)
                                * Rot(bodyTheta);
            float pitchW = Mathf.Clamp01(Mathf.Abs(p.bodyPitch) / 20f);
            float rollW = Mathf.Clamp01(Mathf.Abs(p.bodyRoll) / 30f);
            Vector3 side = new(Mathf.Sign(p.bodyRoll) * 0.95f, -1.55f, 0f);
            Vector3 centre = HindHips * pitchW + side * rollW;
            float bob = -0.06f * mv * Mathf.Abs(Mathf.Sin(2f * phase));
            float hover = altitude + flight * 0.22f * Mathf.Sin(t * 7f);   // rises and dips with the wing beats
            rig.Apply(q, pivotRot, centre, new Vector3(0f, p.bodyLift + leapLift + bob + hover, 0f));
        }

        /// <summary>Pose the body directly (edit-mode tuning of attack reach).</summary>
        public void Preview(in BeastPose p, float leapLift = 0f)
        {
            if (!rig) rig = GetComponent<BeastRig>();
            move = 0f;
            Compose(p, 0f, leapLift);
        }

        void OnHit(HitInfo hit)
        {
            if (rig == null || hit.direction.sqrMagnitude < 1e-6f) return;
            Vector3 d = hit.direction.normalized;
            Vector3 r = hit.point - rig.pivot.position;
            if (r.sqrMagnitude > 1e-4f)
                bodyOmega += rig.pivot.InverseTransformDirection(Vector3.Cross(r.normalized, d)) * (bodyFlinch * hit.impact);
            if (hit.partName == "Head" || hit.partName == "Neck")
            {
                var head = rig[BeastPart.Head];
                Vector3 rh = hit.point - head.position;
                if (rh.sqrMagnitude > 1e-4f)
                    headOmega += head.InverseTransformDirection(Vector3.Cross(rh.normalized, d)) * (headFlinch * hit.impact);
            }
        }

        // damped angular spring on a rotation vector (semi-implicit Euler), clamped
        void Spring(ref Vector3 theta, ref Vector3 omega, float dt, float maxDeg)
        {
            float k = flinchStiffness, c = 2f * flinchDamping * Mathf.Sqrt(k);
            omega += (-k * theta - c * omega) * dt;
            theta += omega * dt;
            float max = maxDeg * Mathf.Deg2Rad;
            if (theta.magnitude > max) theta = theta.normalized * max;
        }

        static Quaternion Rot(Vector3 theta)
        {
            float a = theta.magnitude;
            return a > 1e-5f ? Quaternion.AngleAxis(a * Mathf.Rad2Deg, theta / a) : Quaternion.identity;
        }

        // rotate a limb that hangs down (-Y) towards horizontal direction dir by deg
        static Quaternion Swing(Vector3 dir, float deg) => Quaternion.AngleAxis(deg, Vector3.Cross(Vector3.down, dir));
    }
}

// Procedural animation for the primitive body: idle, walk/run cycle, attacks, dodge roll, death.
// It watches how the character root actually moved this frame (so any driver works: the player
// controller, a dummy, later the enemy AI) and reads the MeleeAttacker / Health on the same object.
//
// Gait: one cycle = two steps. Phase advances with distance travelled / stride length, so feet
// don't slide more when running. Thigh angle = A sin(phase); the knee bends while the leg swings
// forward (cos(phase) > 0); arms swing opposite to the leg on the same side.
//
// Attacks: windup blends from whatever pose the body had when the attack started to the
// "raised" key pose; the active phase interpolates raised -> follow (this is the swing the hitbox
// sweeps); recovery blends from "follow" back into the live locomotion pose.
//
// Clip mode (useClips + an Animator with the baked controller): the same state analysis runs, but
// instead of computing the pose it drives the Animator - locomotion blend tree, one state per
// attack, roll, airborne, death - steps it by hand and lets BodyRig.ApplyAnimated pass the result
// through the active-ragdoll muscles and the leg IK. See BodyAnimator.Clips.cs.
using UnityEngine;

namespace Combat
{
    [RequireComponent(typeof(BodyRig))]
    public partial class BodyAnimator : MonoBehaviour
    {
        [Tooltip("Speed (m/s, at body scale 1) that reads as a walk / as a full run.")]
        public float walkSpeedRef = 3.0f, runSpeedRef = 6.0f;

        /// <summary>0..1 while rolling, negative otherwise. Set by the driver.</summary>
        [HideInInspector] public float rollProgress = -1f;
        /// <summary>0..1 how far into the stagger (recoil) pose. Set by the driver.</summary>
        [HideInInspector] public float staggerWeight;
        /// <summary>Gait phase from the physical legs (arms swing with the real steps); NaN = own cycle.</summary>
        [System.NonSerialized] public float externalPhase = float.NaN;
        /// <summary>For a driver that is not the player (the Mirror copying a jump): true while in the air.</summary>
        public System.Func<bool> airborne;

        BodyRig rig;
        MeleeAttacker attacker;
        Health health;
        PlayerController player;
        Vector3 lastPos;
        Vector3 moveDir = Vector3.forward;   // local horizontal direction of travel
        float speed, move, runBlend, phase, deadBlend, airBlend;
        int seenAttack = -1;
        readonly Quaternion[] pose = new Quaternion[BodyRig.Count];
        readonly Quaternion[] work = new Quaternion[BodyRig.Count];
        readonly Quaternion[] from = new Quaternion[BodyRig.Count];
        readonly Quaternion[] last = new Quaternion[BodyRig.Count];

        static readonly Vector3 Fwd = Vector3.forward, Back = Vector3.back;

        void Start()
        {
            InitClips();
            rig = GetComponent<BodyRig>();
            attacker = GetComponent<MeleeAttacker>();
            health = GetComponent<Health>();
            player = GetComponent<PlayerController>();
            lastPos = transform.position;
            for (int i = 0; i < BodyRig.Count; i++) last[i] = Quaternion.identity;
        }

        /// <summary>The root was moved somewhere else at once (a teleport): don't read it as a run.</summary>
        public void Snap()
        {
            lastPos = transform.position;
            speed = move = runBlend = 0f;
        }

        void OnEnable() => lastPos = transform.position;

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f || rig == null) return;

            // ---- how did the root move this frame?
            Vector3 v = (transform.position - lastPos) / dt;
            lastPos = transform.position;
            v.y = 0f;
            float s = v.magnitude / rig.Scale;
            speed = Mathf.Lerp(speed, s, 1f - Mathf.Exp(-12f * dt));
            if (s > 0.3f)
            {
                Vector3 local = Quaternion.Inverse(transform.rotation) * v;
                local.y = 0f;
                moveDir = Vector3.Slerp(moveDir, local.normalized, 1f - Mathf.Exp(-12f * dt));
            }
            move = Mathf.MoveTowards(move, Mathf.Clamp01(speed / 1.2f), dt * 5f);
            runBlend = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(walkSpeedRef, runSpeedRef, speed));
            float stride = Mathf.Lerp(1.4f, 2.4f, runBlend);              // metres per gait cycle
            phase = float.IsNaN(externalPhase)
                ? Mathf.Repeat(phase + speed * dt / stride * 2f * Mathf.PI, 2f * Mathf.PI)
                : externalPhase;

            bool attacking = attacker && attacker.Busy;
            if (player)
                airBlend = Mathf.MoveTowards(airBlend, player.IsGrounded ? 0f : 1f, dt * 12f);
            else if (airborne != null)
                airBlend = Mathf.MoveTowards(airBlend, airborne() ? 1f : 0f, dt * 12f);
            if (ClipsActive) { DriveClips(dt, attacking); return; }

            Locomotion(out Vector3 hips);
            if (attacking) Attack(ref hips);
            if (airBlend > 0f) AirbornePose(attacking);
            if (staggerWeight > 0f) Stagger(staggerWeight, ref hips);

            Quaternion pivotRot = Quaternion.identity;
            Vector3 pivotCenter = Vector3.zero;
            if (rollProgress >= 0f) Roll(rollProgress, RollWeight(rollProgress), ref hips, out pivotRot, out pivotCenter);
            float k = DeadWeight(dt);
            if (k > 0f) DeadPose(k, ref hips, ref pivotRot, out pivotCenter);

            System.Array.Copy(pose, last, BodyRig.Count);
            rig.Apply(pose, hips, pivotRot, pivotCenter);
        }

        void AirbornePose(bool attacking)
        {
            pose[(int)Bone.ThighL] = Quaternion.Slerp(pose[(int)Bone.ThighL], Swing(Fwd, 40f), airBlend);
            pose[(int)Bone.ShinL] = Quaternion.Slerp(pose[(int)Bone.ShinL], Swing(Back, 65f), airBlend);
            pose[(int)Bone.ThighR] = Quaternion.Slerp(pose[(int)Bone.ThighR], Swing(Fwd, 12f), airBlend);
            pose[(int)Bone.ShinR] = Quaternion.Slerp(pose[(int)Bone.ShinR], Swing(Back, 45f), airBlend);
            if (attacking) return;
            pose[(int)Bone.UpperArmL] = Quaternion.Slerp(pose[(int)Bone.UpperArmL], Swing(Vector3.left, 24f) * Swing(Fwd, 30f), airBlend);
            pose[(int)Bone.UpperArmR] = Quaternion.Slerp(pose[(int)Bone.UpperArmR], Swing(Fwd, 45f), airBlend);
        }

        void Locomotion(out Vector3 hips)
        {
            float sinP = Mathf.Sin(phase), cosP = Mathf.Cos(phase);
            float legA = Mathf.Lerp(28f, 50f, runBlend) * move;
            float kneeA = Mathf.Lerp(40f, 95f, runBlend) * move;
            float armA = Mathf.Lerp(18f, 45f, runBlend) * move;
            float elbow = Mathf.Lerp(15f, 80f, runBlend) * move;
            float lean = Mathf.Lerp(4f, 14f, runBlend) * move;
            float twist = Mathf.Lerp(4f, 9f, runBlend) * move;
            float idle = 1f - move;
            float breathe = Mathf.Sin((Application.isPlaying ? Time.time : 0f) * 1.8f) * 1.5f * idle;

            Vector3 d = moveDir.sqrMagnitude > 0.01f ? moveDir.normalized : Fwd;
            float fwdAmount = Mathf.Abs(d.z);                              // arms swing only for forward/back travel

            // legs: swing along the travel direction, knee bends on the forward swing
            pose[(int)Bone.ThighL] = Swing(d, legA * sinP) * Swing(Fwd, 6f * idle);
            pose[(int)Bone.ThighR] = Swing(d, -legA * sinP) * Swing(Fwd, 6f * idle);
            pose[(int)Bone.ShinL] = Swing(Back, 6f + kneeA * Mathf.Max(0f, cosP) + 6f * idle);
            pose[(int)Bone.ShinR] = Swing(Back, 6f + kneeA * Mathf.Max(0f, -cosP) + 6f * idle);

            // arms: left hangs relaxed, right holds the sword forward
            float armSwing = armA * sinP * fwdAmount;
            pose[(int)Bone.UpperArmL] = Swing(Vector3.left, 8f) * Swing(Fwd, 8f - armSwing);
            pose[(int)Bone.LowerArmL] = Swing(Fwd, 15f + elbow);
            pose[(int)Bone.UpperArmR] = Swing(Vector3.right, 6f) * Swing(Fwd, 22f + 0.6f * armSwing);
            pose[(int)Bone.LowerArmR] = Swing(Fwd, 50f + 0.5f * elbow);

            // torso: lean into the travel direction, counter-twist hips and chest
            pose[(int)Bone.Hips] = Quaternion.AngleAxis(twist * sinP, Vector3.up);
            pose[(int)Bone.Spine] = Tilt(d, lean) * Quaternion.AngleAxis(-2f * twist * sinP, Vector3.up) * Tilt(Fwd, breathe);
            pose[(int)Bone.Head] = Tilt(d, -0.5f * lean) * Quaternion.AngleAxis(twist * sinP, Vector3.up);

            // hips dip when the legs are spread, and sit a little lower in the idle stance
            float bob = float.IsNaN(externalPhase) ? Mathf.Lerp(0.025f, 0.05f, runBlend) * move : 0f;   // the physical legs move the hips themselves
            hips = new Vector3(0f, -bob * sinP * sinP - 0.02f * idle, 0f);
        }

        void Attack(ref Vector3 hips)
        {
            var a = attacker.Current;
            float u = attacker.PhaseProgress;
            if (attacker.AttackId != seenAttack)
            {
                seenAttack = attacker.AttackId;
                System.Array.Copy(last, from, BodyRig.Count);   // start from the pose the body is in now
            }

            KeyPose key;
            switch (attacker.CurrentPhase)
            {
                case MeleeAttacker.Phase.Windup:
                    key = a.raised;
                    ToPose(key, work);
                    float k = Mathf.SmoothStep(0f, 1f, u / a.raiseTime);   // reach the raised pose, then hold it
                    for (int i = 0; i < BodyRig.Count; i++) pose[i] = Quaternion.Slerp(from[i], work[i], k);
                    key = KeyPose.Lerp(default, a.raised, k);
                    break;
                case MeleeAttacker.Phase.Active:
                    key = KeyPose.Lerp(a.raised, a.follow, Mathf.SmoothStep(0f, 1f, u));
                    ToPose(key, pose);
                    break;
                default: // recovery
                    key = a.follow;
                    ToPose(key, work);
                    float w = 1f - Mathf.SmoothStep(0f, 1f, u);
                    for (int i = 0; i < BodyRig.Count; i++) pose[i] = Quaternion.Slerp(pose[i], work[i], w);
                    key = KeyPose.Lerp(default, a.follow, w);
                    break;
            }
            // spread legs shorten the stance: lower the hips so the feet stay on the ground
            hips.y -= 0.84f * (1f - Mathf.Cos(key.stride * Mathf.Deg2Rad));
            // a leap: the body flies along a sine arc over the active phase (hips space is scaled with the body)
            if (a.leapHeight > 0f && attacker.CurrentPhase == MeleeAttacker.Phase.Active)
                hips.y += a.leapHeight * Mathf.Sin(Mathf.PI * u) / Mathf.Max(0.01f, rig.pivot.lossyScale.y);
        }

        /// <summary>Joint rotations (relative to rest) for an attack key pose.</summary>
        public static void ToPose(in KeyPose k, Quaternion[] q)
        {
            q[(int)Bone.Hips] = Quaternion.AngleAxis(k.torsoYaw * 0.3f, Vector3.up);
            q[(int)Bone.Spine] = Quaternion.AngleAxis(k.torsoYaw * 0.7f, Vector3.up) * Tilt(Fwd, k.torsoLean);
            q[(int)Bone.Head] = Tilt(Fwd, -0.6f * k.torsoLean) * Quaternion.AngleAxis(-k.torsoYaw, Vector3.up);   // keep looking ahead
            q[(int)Bone.UpperArmR] = Swing(Dir(k.armYaw), k.armRaise);
            q[(int)Bone.LowerArmR] = Swing(Fwd, k.elbow);
            q[(int)Bone.UpperArmL] = Swing(Vector3.left, 25f) * Swing(Fwd, 20f);                    // balance arm
            q[(int)Bone.LowerArmL] = Swing(Fwd, 45f);
            q[(int)Bone.ThighL] = Swing(Fwd, k.stride);
            q[(int)Bone.ShinL] = Swing(Back, 8f + 0.4f * k.stride);
            q[(int)Bone.ThighR] = Swing(Fwd, -0.8f * k.stride);
            q[(int)Bone.ShinR] = Swing(Back, 14f);
        }

        // Stagger (poise broken): thrown back, arms flung out, knees buckling.
        void Stagger(float w, ref Vector3 hips)
        {
            work[(int)Bone.Hips] = Quaternion.identity;
            work[(int)Bone.Spine] = Tilt(Fwd, -22f) * Quaternion.AngleAxis(12f, Vector3.up);
            work[(int)Bone.Head] = Tilt(Fwd, -18f);
            work[(int)Bone.UpperArmL] = Swing(Vector3.left, 55f) * Swing(Fwd, 25f);
            work[(int)Bone.LowerArmL] = Swing(Fwd, 35f);
            work[(int)Bone.UpperArmR] = Swing(Vector3.right, 50f) * Swing(Fwd, 35f);
            work[(int)Bone.LowerArmR] = Swing(Fwd, 30f);
            work[(int)Bone.ThighL] = Swing(Fwd, 25f);
            work[(int)Bone.ShinL] = Swing(Back, 40f);
            work[(int)Bone.ThighR] = Swing(Fwd, -10f);
            work[(int)Bone.ShinR] = Swing(Back, 30f);
            for (int i = 0; i < BodyRig.Count; i++) pose[i] = Quaternion.Slerp(pose[i], work[i], w);
            hips.y -= 0.12f * w;
        }

        // Dodge roll: blend into a tucked ball, then turn the whole body 360 degrees forward
        // about the centre of that ball. The controller faces the roll direction first,
        // so the roll is always forward in local space.
        static float RollWeight(float t) => Mathf.SmoothStep(0f, 1f, t / 0.12f) * (1f - Mathf.SmoothStep(0f, 1f, (t - 0.8f) / 0.2f));

        void Roll(float t, float w, ref Vector3 hips, out Quaternion pivotRot, out Vector3 pivotCenter)
        {

            work[(int)Bone.Hips] = Quaternion.identity;
            work[(int)Bone.Spine] = Tilt(Fwd, 55f);
            work[(int)Bone.Head] = Tilt(Fwd, 25f);
            work[(int)Bone.UpperArmL] = Swing(Fwd, 70f);
            work[(int)Bone.LowerArmL] = Swing(Fwd, 80f);
            work[(int)Bone.UpperArmR] = Swing(Fwd, 60f);
            work[(int)Bone.LowerArmR] = Swing(Fwd, 70f);
            work[(int)Bone.ThighL] = Swing(Fwd, 95f);
            work[(int)Bone.ThighR] = Swing(Fwd, 95f);
            work[(int)Bone.ShinL] = Swing(Back, 120f);
            work[(int)Bone.ShinR] = Swing(Back, 120f);
            for (int i = 0; i < BodyRig.Count; i++) pose[i] = Quaternion.Slerp(pose[i], work[i], w);

            const float drop = -0.40f;                                     // hips sink into the ball
            hips = Vector3.Lerp(hips, new Vector3(0f, drop, 0f), w);

            float spin = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.08f) / 0.8f));
            pivotRot = Quaternion.AngleAxis(360f * spin, Vector3.right);   // +X turns the top of the body forward
            // centre of the tucked ball, in pivot space: a bit above the sunk hips, in front of them
            float hipsY = PrimitiveBody.HipsHeight - PrimitiveBody.PivotHeight;
            pivotCenter = new Vector3(0f, hipsY + drop + 0.05f, 0.3f) * w;
        }

        // Death: go limp and tip over backwards about a point just above the feet (ragdoll later).
        float DeadWeight(float dt)
        {
            bool dead = health && health.IsDead;
            deadBlend = Mathf.MoveTowards(deadBlend, dead ? 1f : 0f, dt / 0.5f);
            if (deadBlend <= 0f) return 0f;
            return dead ? deadBlend * deadBlend : Mathf.SmoothStep(0f, 1f, deadBlend);   // fall accelerates
        }

        void DeadPose(float k, ref Vector3 hips, ref Quaternion pivotRot, out Vector3 pivotCenter)
        {

            work[(int)Bone.Hips] = Quaternion.identity;
            work[(int)Bone.Spine] = Tilt(Fwd, -10f);
            work[(int)Bone.Head] = Tilt(Fwd, -20f);
            work[(int)Bone.UpperArmL] = Swing(Vector3.left, 70f);
            work[(int)Bone.LowerArmL] = Swing(Fwd, 20f);
            work[(int)Bone.UpperArmR] = Swing(Vector3.right, 60f);
            work[(int)Bone.LowerArmR] = Swing(Fwd, 25f);
            work[(int)Bone.ThighL] = Swing(Vector3.left, 10f);
            work[(int)Bone.ThighR] = Swing(Vector3.right, 10f) * Swing(Fwd, 15f);
            work[(int)Bone.ShinL] = Swing(Back, 5f);
            work[(int)Bone.ShinR] = Swing(Back, 25f);
            for (int i = 0; i < BodyRig.Count; i++) pose[i] = Quaternion.Slerp(pose[i], work[i], k);

            pivotRot = Quaternion.Slerp(pivotRot, Quaternion.AngleAxis(-88f, Vector3.right), k);
            pivotCenter = new Vector3(0f, -PrimitiveBody.PivotHeight + 0.12f, 0f);
        }

        // rotate a limb that hangs down (-Y) towards horizontal direction dir by deg
        static Quaternion Swing(Vector3 dir, float deg) => Quaternion.AngleAxis(deg, Vector3.Cross(Vector3.down, dir));

        // rotate a part that points up (+Y) towards horizontal direction dir by deg
        static Quaternion Tilt(Vector3 dir, float deg) => Quaternion.AngleAxis(deg, Vector3.Cross(Vector3.up, dir));

        // horizontal direction at yaw degrees (0 forward, +90 right)
        static Vector3 Dir(float yawDeg) => new(Mathf.Sin(yawDeg * Mathf.Deg2Rad), 0f, Mathf.Cos(yawDeg * Mathf.Deg2Rad));
    }
}

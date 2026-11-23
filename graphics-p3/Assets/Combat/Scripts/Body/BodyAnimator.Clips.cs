// Clip mode of BodyAnimator: the pose comes from .anim clips played by an Animator instead of code.
//
// Per frame (LateUpdate):
//   1. the same analysis as the code animation (speed, gait phase, attack phase, roll, air, death)
//   2. those values go into the Animator as parameters and layer weights
//        Base     Locomotion  2D blend tree (MoveX, MoveZ): idle / walk / run x 4 directions,
//                             normalized time = gait phase (feet stay in step with the distance moved)
//        Attack   one state per attack, time = progress through windup + active + recovery,
//                 layer weight ramps in over raiseTime and out over the recovery
//        AirLegs / AirArms (avatar masks), Roll (time = roll progress), Dead
//   3. Animator.Update(dt) by hand (the component stays disabled), so the clips are written exactly
//      here, after the controller moved the root and before the muscles look at the pose
//   4. BodyRig.ApplyAnimated: active-ragdoll muscles follow that pose, then the leg IK runs
// The attack timing, hitboxes, cancels and hitstop still come from MeleeAttacker; the clips only
// show the motion, so swapping in other clips (e.g. motion capture) keeps all the combat logic.
//
// The clips are baked from the code animation (Editor/PlayerClipBaker.cs) with the Bake* hooks below.
using UnityEngine;

namespace Combat
{
    public partial class BodyAnimator
    {
        [Header("Clip playback")]
        [Tooltip("Animator with the baked controller. Empty = this body always uses the code animation.")]
        public Animator clipAnimator;
        [Tooltip("Play .anim clips through the Animator (V toggles in play mode) instead of the code animation.")]
        public bool useClips = true;

        public const int LayerAttack = 1, LayerAirLegs = 2, LayerAirArms = 3, LayerRoll = 4, LayerDead = 5;
        public const string AltSuffix = "_b";   // second copy of each attack state, for a repeat of the same attack

        public bool ClipsActive => useClips && clipAnimator && clipAnimator.runtimeAnimatorController;

        static readonly int MoveX = Animator.StringToHash("MoveX"), MoveZ = Animator.StringToHash("MoveZ"),
            Cycle = Animator.StringToHash("Cycle"), RollT = Animator.StringToHash("RollT");

        float clipAttackW, clipAttackW0;
        int clipAttackState, clipSeenAttack = -1;
        string clipAttackParam;

        public static string StateName(string attackName) => attackName.Replace(" ", "");
        public static string TimeParam(string stateName) => "T_" + stateName;

        void InitClips()
        {
            if (!clipAnimator) clipAnimator = GetComponent<Animator>();
            if (!clipAnimator) return;
            clipAnimator.enabled = false;   // stepped by hand in DriveClips
            clipAnimator.applyRootMotion = false;
            clipAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        }

        void Update()
        {
            if (player && clipAnimator && CombatInput.AnimModeTogglePressed)
            {
                useClips = !useClips;
                clipSeenAttack = seenAttack = -1;
            }
        }

        void DriveClips(float dt, bool attacking)
        {
            var A = clipAnimator;

            // ---- locomotion: direction x gait (0 idle, 1 walk, 2 run), time = gait phase
            float gait = move * (1f + runBlend);
            Vector3 d = moveDir.sqrMagnitude > 0.01f ? moveDir.normalized : Fwd;
            A.SetFloat(MoveX, d.x * gait);
            A.SetFloat(MoveZ, d.z * gait);
            A.SetFloat(Cycle, Mathf.Repeat(phase / (2f * Mathf.PI), 1f));   // the legs' phase can be negative

            // ---- attack layer
            if (!(attacking && DriveAttack(A)))
            {
                clipSeenAttack = -1;
                clipAttackW = Mathf.MoveTowards(clipAttackW, 0f, dt * 6f);   // interrupted: let go quickly
            }
            A.SetLayerWeight(LayerAttack, clipAttackW);

            // ---- air, roll, death
            A.SetLayerWeight(LayerAirLegs, airBlend);
            A.SetLayerWeight(LayerAirArms, attacking ? 0f : airBlend);
            bool rolling = rollProgress >= 0f;
            A.SetFloat(RollT, rolling ? rollProgress : 0f);
            A.SetLayerWeight(LayerRoll, rolling ? RollWeight(rollProgress) : 0f);
            A.SetLayerWeight(LayerDead, DeadWeight(dt));

            A.Update(dt);   // evaluate the clips now: writes bones, hips position and pivot

            // the physical legs move the hips themselves: take out the bob baked into the walk/run clips
            if (!float.IsNaN(externalPhase))
            {
                float sinP = Mathf.Sin(phase);
                float bob = Mathf.Lerp(0.025f, 0.05f, runBlend) * move * sinP * sinP * (1f - clipAttackW);
                rig[Bone.Hips].localPosition += Vector3.up * bob;
            }

            rig.ApplyAnimated(dt);
        }

        // Returns false when the controller has no state for this attack (then the layer lets go).
        bool DriveAttack(Animator A)
        {
            var a = attacker.Current;
            if (attacker.AttackId != clipSeenAttack)
            {
                string name = StateName(a.name);
                int main = Animator.StringToHash(name), alt = Animator.StringToHash(name + AltSuffix);
                if (!A.HasState(LayerAttack, main)) return false;
                bool repeat = clipAttackState == main && clipAttackW > 0.01f;   // same attack again: use the copy
                clipAttackState = repeat ? alt : main;
                clipAttackParam = TimeParam(repeat ? name + AltSuffix : name);
                clipSeenAttack = attacker.AttackId;
                clipAttackW0 = clipAttackW;
                A.SetFloat(clipAttackParam, 0f);
                if (clipAttackW > 0.01f)   // combo: blend from the previous swing into this windup
                    A.CrossFadeInFixedTime(clipAttackState, a.windup * a.raiseTime / Mathf.Max(0.01f, attacker.speed), LayerAttack);
                else
                    A.Play(clipAttackState, LayerAttack, 0f);
            }

            float u = attacker.PhaseProgress;
            float total = Mathf.Max(1e-4f, a.windup + a.active + a.recovery);
            float sec;
            switch (attacker.CurrentPhase)
            {
                case MeleeAttacker.Phase.Windup:
                    sec = u * a.windup;
                    clipAttackW = Mathf.Lerp(clipAttackW0, 1f, Mathf.SmoothStep(0f, 1f, u / Mathf.Max(0.01f, a.raiseTime)));
                    break;
                case MeleeAttacker.Phase.Active:
                    sec = a.windup + u * a.active;
                    clipAttackW = 1f;
                    break;
                default:
                    sec = a.windup + a.active + u * a.recovery;
                    clipAttackW = 1f - Mathf.SmoothStep(0f, 1f, u);
                    break;
            }
            A.SetFloat(clipAttackParam, sec / total);
            return true;
        }

        // ------------------------------------------------------------------ hooks for the clip baker
        // The same pose code as the live code animation, sampled at fixed inputs. Poses are relative
        // to rest (BodyRig: local rotation = rest * pose); hips is the offset from the rest position.

        public void BakeLocomotion(float moveAmount, float run, float gaitPhase, Vector3 dir, Quaternion[] outPose, out Vector3 hips)
        {
            move = moveAmount;
            runBlend = run;
            phase = gaitPhase;
            moveDir = dir;
            externalPhase = float.NaN;
            Locomotion(out hips);
            System.Array.Copy(pose, outPose, BodyRig.Count);
        }

        /// <param name="sec">seconds into windup + active + recovery (unscaled attack timings)</param>
        public void BakeAttack(AttackData a, float sec, Quaternion[] outPose, out Vector3 hips)
        {
            BakeLocomotion(0f, 0f, 0f, Fwd, outPose, out hips);
            KeyPose key = sec < a.windup ? a.raised
                : sec < a.windup + a.active ? KeyPose.Lerp(a.raised, a.follow, Mathf.SmoothStep(0f, 1f, (sec - a.windup) / a.active))
                : a.follow;
            ToPose(key, outPose);
            hips.y -= 0.84f * (1f - Mathf.Cos(key.stride * Mathf.Deg2Rad));
        }

        public void BakeAir(Quaternion[] outPose, out Vector3 hips)
        {
            BakeLocomotion(0f, 0f, 0f, Fwd, outPose, out hips);
            airBlend = 1f;
            AirbornePose(false);
            airBlend = 0f;
            System.Array.Copy(pose, outPose, BodyRig.Count);
        }

        /// <param name="t">roll progress 0..1</param>
        public void BakeRoll(float t, Quaternion[] outPose, out Vector3 hips, out Quaternion pivotRot, out Vector3 pivotCenter)
        {
            BakeLocomotion(0f, 0f, 0f, Fwd, outPose, out hips);
            Roll(t, 1f, ref hips, out pivotRot, out pivotCenter);
            System.Array.Copy(pose, outPose, BodyRig.Count);
        }

        public void BakeDeath(Quaternion[] outPose, out Vector3 hips, out Quaternion pivotRot, out Vector3 pivotCenter)
        {
            BakeLocomotion(0f, 0f, 0f, Fwd, outPose, out hips);
            pivotRot = Quaternion.identity;
            DeadPose(1f, ref hips, ref pivotRot, out pivotCenter);
            System.Array.Copy(pose, outPose, BodyRig.Count);
        }
    }
}

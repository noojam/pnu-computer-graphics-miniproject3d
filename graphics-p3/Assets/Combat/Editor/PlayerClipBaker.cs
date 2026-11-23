// Bakes the player's code animation into real .anim clips plus an Animator Controller, so the
// player can be animated by clip playback (BodyAnimator clip mode) with the active ragdoll and the
// physical legs still on top. Called by ArenaBuilder for the player; any clip in the controller can
// later be replaced by another one (hand-keyed, motion capture) that animates the same transforms.
//
//   Assets/Combat/Animations/Player/
//     Idle, Walk_F/B/L/R, Run_F/B/L/R   one gait cycle each (looping)
//     <attack>.anim                     windup (raised, held) -> swing -> follow, real seconds
//     Air, Roll, Death
//     PlayerBody.controller, Legs.mask, Arms.mask
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Combat.EditorTools
{
    public static class PlayerClipBaker
    {
        public const string Dir = "Assets/Combat/Animations/Player";
        const float Fps = 60f;
        static readonly Vector3 F = Vector3.forward, B = Vector3.back, L = Vector3.left, R = Vector3.right;

        public static RuntimeAnimatorController Bake(GameObject player, IEnumerable<AttackData> attacks)
        {
            Directory.CreateDirectory(Dir);
            var rig = player.GetComponent<BodyRig>();
            var anim = player.GetComponent<BodyAnimator>();
            var root = player.transform;
            var pose = new Quaternion[BodyRig.Count];

            // ---- locomotion: one gait cycle per clip, length = stride / speed
            AnimationClip Gait(string name, float move, float run, Vector3 dir, float seconds)
            {
                const int n = 32;
                return Clip(name, rig, root, n, seconds, true, i =>
                {
                    anim.BakeLocomotion(move, run, 2f * Mathf.PI * i / n, dir, pose, out var hips);
                    return (pose, hips, Quaternion.identity, Vector3.zero);
                });
            }
            var idle = Gait("Idle", 0f, 0f, F, 1f);
            float walkCycle = 1.4f / anim.walkSpeedRef, runCycle = 2.4f / anim.runSpeedRef;
            var walk = new[] { Gait("Walk_F", 1f, 0f, F, walkCycle), Gait("Walk_B", 1f, 0f, B, walkCycle), Gait("Walk_L", 1f, 0f, L, walkCycle), Gait("Walk_R", 1f, 0f, R, walkCycle) };
            var run = new[] { Gait("Run_F", 1f, 1f, F, runCycle), Gait("Run_B", 1f, 1f, B, runCycle), Gait("Run_L", 1f, 1f, L, runCycle), Gait("Run_R", 1f, 1f, R, runCycle) };

            // ---- attacks, in real seconds of the listed timings
            var attackClips = new List<(string state, AnimationClip clip)>();
            var seen = new HashSet<string>();
            foreach (var a in attacks)
            {
                if (a == null || !seen.Add(BodyAnimator.StateName(a.name))) continue;
                float total = a.windup + a.active + a.recovery;
                int n = Mathf.Max(2, Mathf.CeilToInt(total * Fps));
                var clip = Clip(BodyAnimator.StateName(a.name), rig, root, n, total, false, i =>
                {
                    anim.BakeAttack(a, total * i / n, pose, out var hips);
                    return (pose, hips, Quaternion.identity, Vector3.zero);
                });
                attackClips.Add((BodyAnimator.StateName(a.name), clip));
            }

            // ---- air, roll, death
            var air = Clip("Air", rig, root, 1, 1f / Fps, false, _ =>
            {
                anim.BakeAir(pose, out var hips);
                return (pose, hips, Quaternion.identity, Vector3.zero);
            });
            float rollSec = player.TryGetComponent<PlayerController>(out var pc) ? pc.rollDuration : 0.55f;
            var roll = Clip("Roll", rig, root, 60, rollSec, false, i =>
            {
                anim.BakeRoll(i / 60f, pose, out var hips, out var pr, out var pcen);
                return (pose, hips, pr, pcen);
            });
            var death = Clip("Death", rig, root, 1, 1f / Fps, false, _ =>
            {
                anim.BakeDeath(pose, out var hips, out var pr, out var pcen);
                return (pose, hips, pr, pcen);
            });

            var legs = Mask("Legs", rig, root, Bone.ThighL, Bone.ShinL, Bone.ThighR, Bone.ShinR);
            var arms = Mask("Arms", rig, root, Bone.UpperArmL, Bone.UpperArmR);
            AssetDatabase.SaveAssets();
            return Controller(idle, walk, run, attackClips, air, roll, death, legs, arms);
        }

        // ------------------------------------------------------------------ clip writing
        delegate (Quaternion[] pose, Vector3 hips, Quaternion pivotRot, Vector3 pivotCenter) Sampler(int i);

        // samples 0..n at times seconds * i / n; every clip animates every bone, the hips position
        // and the pivot, so layers and blends never leave a transform unanimated
        static AnimationClip Clip(string name, BodyRig rig, Transform root, int n, float seconds, bool loop, Sampler sample)
        {
            int tracks = BodyRig.Count + 1;   // bones + pivot rotation
            var rot = new AnimationCurve[tracks, 4];
            var pos = new AnimationCurve[2, 3];   // hips, pivot
            for (int t = 0; t < tracks; t++) for (int c = 0; c < 4; c++) rot[t, c] = new AnimationCurve();
            for (int t = 0; t < 2; t++) for (int c = 0; c < 3; c++) pos[t, c] = new AnimationCurve();
            var prev = new Quaternion[tracks];

            for (int i = 0; i <= n; i++)
            {
                float time = seconds * i / n;
                var (pose, hips, pivotRot, pivotCenter) = sample(i);
                for (int t = 0; t < tracks; t++)
                {
                    Quaternion q = t < BodyRig.Count ? rig.RestRotation(t) * pose[t] : pivotRot;
                    if (i > 0 && Quaternion.Dot(prev[t], q) < 0f) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);   // shortest path between keys
                    prev[t] = q;
                    Key(rot[t, 0], time, q.x); Key(rot[t, 1], time, q.y); Key(rot[t, 2], time, q.z); Key(rot[t, 3], time, q.w);
                }
                Vector3 hp = rig.HipsRestPosition + hips, pp = rig.PivotPosition(pivotRot, pivotCenter);
                for (int c = 0; c < 3; c++) { Key(pos[0, c], time, hp[c]); Key(pos[1, c], time, pp[c]); }
            }

            string path = $"{Dir}/{name}.anim";
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (clip) clip.ClearCurves();
            else { clip = new AnimationClip(); AssetDatabase.CreateAsset(clip, path); }
            clip.frameRate = Fps;

            string[] comp = { "x", "y", "z", "w" };
            for (int t = 0; t < tracks; t++)
            {
                string tp = AnimationUtility.CalculateTransformPath(t < BodyRig.Count ? rig.bones[t] : rig.pivot, root);
                for (int c = 0; c < 4; c++)
                    AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(tp, typeof(Transform), "m_LocalRotation." + comp[c]), Linear(rot[t, c]));
            }
            string hipsPath = AnimationUtility.CalculateTransformPath(rig[Bone.Hips], root);
            string pivotPath = AnimationUtility.CalculateTransformPath(rig.pivot, root);
            for (int c = 0; c < 3; c++)
            {
                AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(hipsPath, typeof(Transform), "m_LocalPosition." + comp[c]), Linear(pos[0, c]));
                AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(pivotPath, typeof(Transform), "m_LocalPosition." + comp[c]), Linear(pos[1, c]));
            }
            clip.EnsureQuaternionContinuity();

            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = loop;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            EditorUtility.SetDirty(clip);
            return clip;
        }

        static void Key(AnimationCurve c, float t, float v) => c.AddKey(new Keyframe(t, v));

        // dense samples: straight lines between them (no overshoot at the held poses)
        static AnimationCurve Linear(AnimationCurve c)
        {
            for (int i = 0; i < c.length; i++)
            {
                AnimationUtility.SetKeyLeftTangentMode(c, i, AnimationUtility.TangentMode.Linear);
                AnimationUtility.SetKeyRightTangentMode(c, i, AnimationUtility.TangentMode.Linear);
            }
            return c;
        }

        // generic (transform) mask: only the listed bones are taken from that layer
        static AvatarMask Mask(string name, BodyRig rig, Transform root, params Bone[] active)
        {
            string path = $"{Dir}/{name}.mask";
            var mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(path);
            if (!mask) { mask = new AvatarMask(); AssetDatabase.CreateAsset(mask, path); }
            var on = new HashSet<Bone>(active);
            mask.transformCount = BodyRig.Count + 1;
            mask.SetTransformPath(0, AnimationUtility.CalculateTransformPath(rig.pivot, root));
            mask.SetTransformActive(0, false);
            for (int i = 0; i < BodyRig.Count; i++)
            {
                mask.SetTransformPath(i + 1, AnimationUtility.CalculateTransformPath(rig.bones[i], root));
                mask.SetTransformActive(i + 1, on.Contains((Bone)i));
            }
            EditorUtility.SetDirty(mask);
            return mask;
        }

        // ------------------------------------------------------------------ controller
        static RuntimeAnimatorController Controller(AnimationClip idle, AnimationClip[] walk, AnimationClip[] run,
            List<(string state, AnimationClip clip)> attacks, AnimationClip air, AnimationClip roll, AnimationClip death,
            AvatarMask legs, AvatarMask arms)
        {
            string path = $"{Dir}/PlayerBody.controller";
            AssetDatabase.DeleteAsset(path);
            var ctrl = AnimatorController.CreateAnimatorControllerAtPath(path);
            foreach (var p in new[] { "MoveX", "MoveZ", "Cycle", "RollT" })
                ctrl.AddParameter(p, AnimatorControllerParameterType.Float);

            // base: locomotion blend tree, directions on two rings (walk r = 1, run r = 2)
            var loco = ctrl.CreateBlendTreeInController("Locomotion", out var tree, 0);
            tree.blendType = BlendTreeType.FreeformDirectional2D;
            tree.blendParameter = "MoveX";
            tree.blendParameterY = "MoveZ";
            tree.AddChild(idle, Vector2.zero);
            Vector2[] dirs = { Vector2.up, Vector2.down, Vector2.left, Vector2.right };
            for (int i = 0; i < 4; i++) tree.AddChild(walk[i], dirs[i]);
            for (int i = 0; i < 4; i++) tree.AddChild(run[i], dirs[i] * 2f);
            TimeDriven(loco, "Cycle");

            var attackSm = Layer(ctrl, "Attack", null);
            foreach (var (state, clip) in attacks)
                foreach (var name in new[] { state, state + BodyAnimator.AltSuffix })
                {
                    string param = BodyAnimator.TimeParam(name);
                    ctrl.AddParameter(param, AnimatorControllerParameterType.Float);
                    var s = attackSm.AddState(name);
                    s.motion = clip;
                    TimeDriven(s, param);
                }
            Layer(ctrl, "AirLegs", legs).AddState("Air").motion = air;
            Layer(ctrl, "AirArms", arms).AddState("Air").motion = air;
            var r = Layer(ctrl, "Roll", null).AddState("Roll");
            r.motion = roll;
            TimeDriven(r, "RollT");
            Layer(ctrl, "Dead", null).AddState("Death").motion = death;

            EditorUtility.SetDirty(ctrl);
            AssetDatabase.SaveAssets();
            return ctrl;
        }

        static void TimeDriven(AnimatorState s, string param)
        {
            s.timeParameterActive = true;   // normalized time comes from the parameter, not the clock
            s.timeParameter = param;
        }

        // override layer, weight set from code every frame
        static AnimatorStateMachine Layer(AnimatorController ctrl, string name, AvatarMask mask)
        {
            ctrl.AddLayer(name);
            var layers = ctrl.layers;
            int i = layers.Length - 1;
            layers[i].blendingMode = AnimatorLayerBlendingMode.Override;
            layers[i].defaultWeight = 0f;
            layers[i].avatarMask = mask;
            ctrl.layers = layers;
            return layers[i].stateMachine;
        }
    }
}

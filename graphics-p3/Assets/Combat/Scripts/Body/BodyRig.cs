// The joints of a primitive-shape character and the single place where their final pose is written.
//
// Layers, applied every frame by Apply():
//   rest      the bind pose captured when the body was built (arms down, legs straight)
//   pose      what the animator wants this frame, relative to rest
//   additive  extra rotation on top (hit flinch, active-ragdoll muscles), relative to the animated pose
// final local rotation = rest * pose * additive
// An optional filter (ActiveRagdoll) sees the animated pose each frame and sets the additive layer.
// The pose comes either from code (BodyAnimator -> Apply) or from .anim clips played by an Animator
// (BodyAnimator -> Animator.Update -> ApplyAnimated); everything after that is the same.
using UnityEngine;

namespace Combat
{
    public enum Bone
    {
        Hips, Spine, Head,
        UpperArmL, LowerArmL, UpperArmR, LowerArmR,
        ThighL, ShinL, ThighR, ShinR,
    }

    [DisallowMultipleComponent]
    public class BodyRig : MonoBehaviour
    {
        public const int Count = 11;

        [Tooltip("Whole-body pivot (rolls, falls). Child of the character root.")]
        public Transform pivot;
        public Transform[] bones = new Transform[Count];
        [Tooltip("Right-hand socket the weapon hangs from.")]
        public Transform weaponSocket;

        [SerializeField, HideInInspector] Quaternion[] restRot = new Quaternion[Count];
        [SerializeField, HideInInspector] Vector3[] restPos = new Vector3[Count];
        [SerializeField, HideInInspector] Vector3 hipsRestPos;
        [SerializeField, HideInInspector] Vector3 pivotRestPos;

        /// <summary>Extra rotation per bone on top of the animation (identity = none).</summary>
        public readonly Quaternion[] additive = Identities(Count);

        public Transform this[Bone b] => bones[(int)b];
        public float Scale => pivot ? pivot.localScale.y : 1f;

        static Quaternion[] Identities(int n)
        {
            var a = new Quaternion[n];
            for (int i = 0; i < n; i++) a[i] = Quaternion.identity;
            return a;
        }

        /// <summary>Store the current local transforms as the rest pose. Called once by the builder.</summary>
        public void CaptureRest()
        {
            for (int i = 0; i < Count; i++)
            {
                restRot[i] = bones[i].localRotation;
                restPos[i] = bones[i].localPosition;
            }
            hipsRestPos = bones[(int)Bone.Hips].localPosition;
            pivotRestPos = pivot.localPosition;
        }

        public Quaternion RestRotation(int bone) => restRot[bone];
        public Vector3 HipsRestPosition => hipsRestPos;
        public Vector3 PivotRestPosition => pivotRestPos;

        /// <summary>Local pivot position that turns the body by pivotRot about pivotCenter (pivot space).</summary>
        public Vector3 PivotPosition(Quaternion pivotRot, Vector3 pivotCenter)
        {
            Vector3 c = Vector3.Scale(pivot.localScale, pivotCenter);
            return pivotRestPos + c - pivotRot * c;
        }

        /// <summary>Put every joint back exactly at rest (after physics moved them as a ragdoll).</summary>
        public void RestoreRest()
        {
            for (int i = 0; i < Count; i++)
            {
                bones[i].localPosition = restPos[i];
                bones[i].localRotation = restRot[i];
                additive[i] = Quaternion.identity;
            }
            pivot.localPosition = pivotRestPos;
            pivot.localRotation = Quaternion.identity;
        }

        /// <summary>Parent bone of each bone (-1 for the hips).</summary>
        public static readonly int[] Parent =
        {
            -1, (int)Bone.Hips, (int)Bone.Spine,
            (int)Bone.Spine, (int)Bone.UpperArmL, (int)Bone.Spine, (int)Bone.UpperArmR,
            (int)Bone.Hips, (int)Bone.ThighL, (int)Bone.Hips, (int)Bone.ThighR,
        };

        /// <summary>Gets the animated pose every frame just before it is written, and may set
        /// <see cref="additive"/> from it (the active-ragdoll muscles).</summary>
        public interface IPoseFilter
        {
            /// <param name="target">animated local rotation per bone (rest * pose), this frame</param>
            void FilterPose(BodyRig rig, Quaternion[] target, float dt);
        }

        [System.NonSerialized] public IPoseFilter filter;
        /// <summary>Called with dt after the pose has been written to the transforms (leg IK).</summary>
        public event System.Action<float> AfterApply;
        readonly Quaternion[] target = Identities(Count);

        /// <param name="pose">rotation per bone relative to rest</param>
        /// <param name="hipsOffset">hips translation in pivot space (bob, crouch)</param>
        /// <param name="pivotRot">whole-body rotation</param>
        /// <param name="pivotCenter">point the body rotates about, in pivot space</param>
        public void Apply(Quaternion[] pose, Vector3 hipsOffset, Quaternion pivotRot, Vector3 pivotCenter)
        {
            for (int i = 0; i < Count; i++) target[i] = restRot[i] * pose[i];
            filter?.FilterPose(this, target, Time.deltaTime);
            for (int i = 0; i < Count; i++)
                bones[i].localRotation = target[i] * additive[i];
            bones[(int)Bone.Hips].localPosition = hipsRestPos + hipsOffset;

            // rotate about pivotCenter instead of the pivot origin
            pivot.localPosition = PivotPosition(pivotRot, pivotCenter);
            pivot.localRotation = pivotRot;

            AfterApply?.Invoke(Time.deltaTime);
        }

        /// <summary>
        /// Same as <see cref="Apply"/>, but the pose was already written to the transforms by an
        /// Animator playing .anim clips (bones, hips position, pivot). That pose becomes the target
        /// the muscles follow; the filter and the leg IK then run exactly as with the code animation.
        /// </summary>
        public void ApplyAnimated(float dt)
        {
            for (int i = 0; i < Count; i++) target[i] = bones[i].localRotation;
            filter?.FilterPose(this, target, dt);
            for (int i = 0; i < Count; i++)
                bones[i].localRotation = target[i] * additive[i];
            AfterApply?.Invoke(dt);
        }
    }
}

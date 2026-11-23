// Joints of the four-legged monster and the one place their final pose is written
// (same idea as BodyRig: final local rotation = rest * pose).
using UnityEngine;

namespace Combat
{
    public enum BeastPart
    {
        Torso, Neck, Head, Jaw,
        FrontUpperL, FrontLowerL, FrontUpperR, FrontLowerR,
        HindUpperL, HindLowerL, HindUpperR, HindLowerR,
        Tail0, Tail1, Tail2, Tail3,
    }

    [DisallowMultipleComponent]
    public class BeastRig : MonoBehaviour
    {
        public const int Count = 16;

        [Tooltip("Whole-body pivot at the centre of the torso")]
        public Transform pivot;
        public Transform[] parts = new Transform[Count];
        public Renderer[] eyes = new Renderer[0];

        [SerializeField, HideInInspector] Quaternion[] restRot = new Quaternion[Count];
        [SerializeField, HideInInspector] Vector3 pivotRestPos;

        public Transform this[BeastPart p] => parts[(int)p];

        public void CaptureRest()
        {
            for (int i = 0; i < Count; i++) restRot[i] = parts[i].localRotation;
            pivotRestPos = pivot.localPosition;
        }

        /// <param name="pose">rotation per part relative to rest</param>
        /// <param name="pivotRot">whole-body rotation, about pivotCenter (pivot space)</param>
        /// <param name="pivotOffset">whole-body translation (root space)</param>
        public void Apply(Quaternion[] pose, Quaternion pivotRot, Vector3 pivotCenter, Vector3 pivotOffset)
        {
            for (int i = 0; i < Count; i++) parts[i].localRotation = restRot[i] * pose[i];
            pivot.localPosition = pivotRestPos + pivotOffset + pivotCenter - pivotRot * pivotCenter;
            pivot.localRotation = pivotRot;
        }
    }
}

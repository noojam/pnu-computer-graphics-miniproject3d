// Marks something the player can lock on to. Every enabled target is in LockOnTarget.All.
using System.Collections.Generic;
using UnityEngine;

namespace Combat
{
    public class LockOnTarget : MonoBehaviour
    {
        public static readonly List<LockOnTarget> All = new();

        [Tooltip("Point the camera and reticle aim at (chest). Defaults to 1.2 m above the root.")]
        public Transform point;
        [Tooltip("Turn off when the target dies or should not be selectable.")]
        public bool targetable = true;
        [Tooltip("Extra camera distance while locked on (big monsters)")]
        public float cameraDistanceBonus;

        public bool CanBeTargeted => isActiveAndEnabled && targetable;
        public Vector3 Position => point ? point.position : transform.position + Vector3.up * 1.2f;

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);
    }
}

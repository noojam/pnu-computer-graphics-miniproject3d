// The parts of a body that can be hit: capsules stored in the local space of the transform they
// follow (a bone of a humanoid, a leg of the monster), so they move with the animation.
// Tests are plain capsule-vs-capsule math (no physics colliders).
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Combat
{
    [Serializable]
    public struct HurtCapsule
    {
        public string label;
        public Transform part;   // what the capsule follows
        public Bone bone;        // humanoid bone (flinch / ragdoll); unused on other bodies
        public Vector3 a, b;     // segment ends in part space (a == b: sphere)
        public float radius;     // in part space (scales with the body)

        public HurtCapsule(Transform part, Bone bone, Vector3 a, Vector3 b, float radius)
        {
            label = bone.ToString(); this.part = part; this.bone = bone; this.a = a; this.b = b; this.radius = radius;
        }

        public HurtCapsule(string label, Transform part, Vector3 a, Vector3 b, float radius)
        {
            this.label = label; this.part = part; bone = Bone.Hips; this.a = a; this.b = b; this.radius = radius;
        }
    }

    public class Hurtboxes : MonoBehaviour
    {
        public static readonly List<Hurtboxes> All = new();

        public HurtCapsule[] capsules = Array.Empty<HurtCapsule>();

        [Header("World-space size of the body (broad phase, HUD)")]
        public float boundHeight = 0.9f;   // centre of the bounding sphere above the root
        public float boundRadius = 1.3f;
        public float topHeight = 2.15f;    // where an HP bar goes

        public Health Health { get; private set; }

        // scale with the body (a boss that grows when enraged)
        public Vector3 BoundCenter => transform.position + Vector3.up * (boundHeight * transform.lossyScale.y);
        public float BoundRadius => boundRadius * transform.lossyScale.x;

        bool? enemySide;
        /// <summary>On the bosses' side (IEnemySide): their own attacks pass through it.</summary>
        public bool EnemySide => enemySide ??= GetComponent<IEnemySide>() != null;

        void Awake() => Health = GetComponent<Health>();
        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        public void World(int i, out Vector3 a, out Vector3 b, out float r)
        {
            var c = capsules[i];
            a = c.part.TransformPoint(c.a);
            b = c.part.TransformPoint(c.b);
            r = c.radius * c.part.lossyScale.x;
        }

        /// <summary>Does the capsule p-q (radius r) touch any part? Returns the deepest contact.</summary>
        public bool Test(Vector3 p, Vector3 q, float r, out Vector3 point, out Bone bone, out string label)
        {
            point = default;
            bone = Bone.Spine;
            label = "";
            float bestDepth = 0f;
            bool found = false;
            for (int i = 0; i < capsules.Length; i++)
            {
                if (!capsules[i].part) continue;
                World(i, out var a, out var b, out float cr);
                float d2 = CapsuleMath.SegmentSegmentSqr(p, q, a, b, out var onHitbox, out var onBody);
                float reach = r + cr;
                if (d2 > reach * reach) continue;
                float depth = reach - Mathf.Sqrt(d2);
                if (found && depth <= bestDepth) continue;
                found = true;
                bestDepth = depth;
                bone = capsules[i].bone;
                label = capsules[i].label;
                Vector3 n = onHitbox - onBody;   // from the body axis towards the hitbox
                point = onBody + (n.sqrMagnitude > 1e-8f ? n.normalized * cr : Vector3.zero);
            }
            return found;
        }
    }
}

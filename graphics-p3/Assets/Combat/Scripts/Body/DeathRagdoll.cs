// Death ragdoll: when HP reaches 0 the animation stops and the 11 joints become physics bodies.
//
//   bodies    a Rigidbody per joint, mass split like a human body, with the joint's hurt capsule
//             as its collider (so the ragdoll is exactly as big as what could be hit)
//   joints    elbows and knees are hinges that only bend the natural way; hips, shoulders, neck
//             and spine are CharacterJoints (twist + two swing limits)
//   push      the killing blow's direction throws the body, extra at the struck part
//
// On revive everything added is removed and the joints snap back to rest; the character stands up
// where its hips ended (or wherever the owner moved it first, e.g. an enemy's spawn point).
// Ragdolls live on the "Ragdoll" layer, which ignores the "Character" layer, so corpses never
// block the living or the camera.
using System.Collections.Generic;
using UnityEngine;

namespace Combat
{
    [RequireComponent(typeof(BodyRig), typeof(Health))]
    public class DeathRagdoll : MonoBehaviour
    {
        public const string LayerName = "Ragdoll";

        public float totalMass = 75f;
        [Tooltip("Speed (m/s) the killing blow gives the whole body, per unit of impact.")]
        public float throwSpeed = 1.2f;
        [Tooltip("Extra impulse (N s) at the struck part, per unit of impact.")]
        public float strikeImpulse = 12f;
        [Tooltip("On revive, move the character to where its body lies.")]
        public bool reviveAtBody = true;

        // share of the total mass per bone (Hips, Spine, Head, arms L, arms R, legs L, legs R)
        static readonly float[] MassShare = { 0.16f, 0.24f, 0.08f, 0.03f, 0.025f, 0.03f, 0.025f, 0.11f, 0.06f, 0.11f, 0.06f };

        // Sign between a hinge's reported angle and a positive rotation about the joint's +X.
        // Checked in play mode: hinge.angle == bend now - bend at creation (DebugHinge), so +1.
        const float HingeSign = 1f;

        public bool Active { get; private set; }

        BodyRig rig;
        Health health;
        Hurtboxes hurt;
        BodyAnimator anim;
        Collider[] rootColliders;
        HitInfo lastHit;
        bool haveHit;
        readonly Rigidbody[] bodies = new Rigidbody[BodyRig.Count];
        readonly int[] oldLayers = new int[BodyRig.Count];
        readonly List<Component> added = new();

        void Awake()
        {
            rig = GetComponent<BodyRig>();
            health = GetComponent<Health>();
            hurt = GetComponent<Hurtboxes>();
            anim = GetComponent<BodyAnimator>();
            health.Hit += h => { lastHit = h; haveHit = true; };
            health.Died += Go;
            health.Revived += Restore;
        }

        void Go()
        {
            if (Active) return;
            Active = true;
            int ragLayer = LayerMask.NameToLayer(LayerName);
            int charLayer = Layers.Character;
            if (ragLayer >= 0 && charLayer >= 0) Physics.IgnoreLayerCollision(ragLayer, charLayer, true);

            if (anim) anim.enabled = false;
            rootColliders = GetComponents<Collider>();          // CharacterController / capsule
            foreach (var c in rootColliders) c.enabled = false;

            float shareSum = 0f;
            foreach (var s in MassShare) shareSum += s;

            // bodies + colliders
            for (int i = 0; i < BodyRig.Count; i++)
            {
                var bone = rig.bones[i];
                oldLayers[i] = bone.gameObject.layer;
                if (ragLayer >= 0) bone.gameObject.layer = ragLayer;
                var rb = bone.gameObject.AddComponent<Rigidbody>();
                rb.mass = totalMass * MassShare[i] / shareSum;
                rb.interpolation = RigidbodyInterpolation.Interpolate;
                rb.solverIterations = 12;
                rb.angularDamping = 0.5f;
                bodies[i] = rb;
                added.Add(rb);
                AddCollider(i, bone);
            }

            // joints to the parent body
            for (int i = 1; i < BodyRig.Count; i++)
            {
                var parent = bodies[BodyRig.Parent[i]];
                switch ((Bone)i)
                {
                    case Bone.ShinL: case Bone.ShinR: Hinge(i, parent, -5f, 140f); break;          // knee: bends back
                    case Bone.LowerArmL: case Bone.LowerArmR: Hinge(i, parent, -145f, 5f); break;  // elbow: bends forward
                    case Bone.Spine: Character(i, parent, 20f, 30f, 20f); break;
                    case Bone.Head: Character(i, parent, 35f, 40f, 30f); break;
                    case Bone.UpperArmL: case Bone.UpperArmR: Character(i, parent, 30f, 80f, 60f); break;
                    default: Character(i, parent, 15f, 70f, 30f); break;                             // thighs
                }
            }

            // the killing blow throws the body
            if (haveHit)
            {
                Vector3 d = lastHit.direction.sqrMagnitude > 1e-6f ? lastHit.direction.normalized : -transform.forward;
                Vector3 v = (new Vector3(d.x, 0f, d.z) + Vector3.up * 0.3f) * (throwSpeed * lastHit.impact);
                foreach (var rb in bodies) rb.linearVelocity = v;
                bodies[(int)lastHit.bone].AddForceAtPosition(d * (strikeImpulse * lastHit.impact), lastHit.point, ForceMode.Impulse);
            }
        }

        void AddCollider(int i, Transform bone)
        {
            if (hurt == null) return;
            foreach (var c in hurt.capsules)
            {
                if ((int)c.bone != i) continue;
                Vector3 axis = c.b - c.a;
                if (axis.sqrMagnitude < 1e-6f)
                {
                    var s = bone.gameObject.AddComponent<SphereCollider>();
                    s.center = c.a;
                    s.radius = c.radius;
                    added.Add(s);
                }
                else
                {
                    var cap = bone.gameObject.AddComponent<CapsuleCollider>();
                    cap.center = (c.a + c.b) * 0.5f;
                    cap.radius = c.radius;
                    cap.height = axis.magnitude + 2f * c.radius;
                    // capsule direction: the dominant axis of the segment (0 = X, 1 = Y, 2 = Z)
                    Vector3 ab = new(Mathf.Abs(axis.x), Mathf.Abs(axis.y), Mathf.Abs(axis.z));
                    cap.direction = ab.x >= ab.y && ab.x >= ab.z ? 0 : ab.y >= ab.z ? 1 : 2;
                    added.Add(cap);
                }
                return;
            }
        }

        // hinge about the joint's local X; limits are given as the bend from rest (degrees,
        // positive = rotation about +X) and converted to the hinge's frame, whose zero is the
        // bend the joint has right now
        void Hinge(int i, Rigidbody parent, float minFromRest, float maxFromRest)
        {
            var bone = rig.bones[i];
            Quaternion q = Quaternion.Inverse(rig.RestRotation(i)) * bone.localRotation;
            float now = Mathf.DeltaAngle(0f, 2f * Mathf.Atan2(q.x, q.w) * Mathf.Rad2Deg);   // twist about X

            var h = bone.gameObject.AddComponent<HingeJoint>();
            h.connectedBody = parent;
            h.anchor = Vector3.zero;
            h.axis = Vector3.right;
            float a = (minFromRest - now) * HingeSign, b = (maxFromRest - now) * HingeSign;
            h.limits = new JointLimits { min = Mathf.Min(a, b), max = Mathf.Max(a, b) };
            h.useLimits = true;
            added.Add(h);
        }

        void Character(int i, Rigidbody parent, float twist, float swing1, float swing2)
        {
            var j = rig.bones[i].gameObject.AddComponent<CharacterJoint>();
            j.connectedBody = parent;
            j.anchor = Vector3.zero;
            j.axis = Vector3.up;            // twist along the limb
            j.swingAxis = Vector3.right;
            j.lowTwistLimit = new SoftJointLimit { limit = -twist };
            j.highTwistLimit = new SoftJointLimit { limit = twist };
            j.swing1Limit = new SoftJointLimit { limit = swing1 };
            j.swing2Limit = new SoftJointLimit { limit = swing2 };
            j.enableProjection = true;      // keeps limbs from stretching apart
            added.Add(j);
        }

        void Restore()
        {
            if (!Active) return;
            Active = false;
            Vector3 hips = rig.bones[(int)Bone.Hips].position;

            // joints before the bodies they connect
            for (int k = added.Count - 1; k >= 0; k--) if (added[k] is Joint) DestroyImmediate(added[k]);
            for (int k = added.Count - 1; k >= 0; k--) if (added[k] != null && !(added[k] is Rigidbody)) DestroyImmediate(added[k]);
            for (int k = added.Count - 1; k >= 0; k--) if (added[k] != null) DestroyImmediate(added[k]);
            added.Clear();
            for (int i = 0; i < BodyRig.Count; i++) rig.bones[i].gameObject.layer = oldLayers[i];

            if (reviveAtBody) transform.position = new Vector3(hips.x, transform.position.y, hips.z);
            rig.RestoreRest();
            foreach (var c in rootColliders) if (c) c.enabled = true;
            if (anim) anim.enabled = true;
            haveHit = false;
        }

        /// <summary>For tests: hinge angle vs. measured bend about +X of one joint.</summary>
        public string DebugHinge(Bone b)
        {
            var h = rig.bones[(int)b].GetComponent<HingeJoint>();
            if (!h) return "-";
            Quaternion q = Quaternion.Inverse(rig.RestRotation((int)b)) * rig.bones[(int)b].localRotation;
            float bend = Mathf.DeltaAngle(0f, 2f * Mathf.Atan2(q.x, q.w) * Mathf.Rad2Deg);
            return $"{b}: hinge {h.angle:0} limits [{h.limits.min:0},{h.limits.max:0}] bend-from-rest {bend:0}";
        }
    }
}

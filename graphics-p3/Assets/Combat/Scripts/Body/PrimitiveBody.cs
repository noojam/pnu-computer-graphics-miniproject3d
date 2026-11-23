// Builds a 1.8 m humanoid out of Unity's primitive shapes (cube, sphere, capsule, cylinder).
// Every body part has its own colour so the parts read clearly, and every movable part hangs
// from an empty "joint" transform placed at the anatomical pivot (hip, knee, shoulder, ...),
// so rotating a joint swings the part the way a limb swings.
//
//   Root (character, at the feet)
//   └ Body (pivot: whole-body rotation for rolls)
//     └ Hips ─ Spine ─ Head
//            │       ├ UpperArmL ─ LowerArmL
//            │       └ UpperArmR ─ LowerArmR ─ WeaponSocket ─ Sword
//            ├ ThighL ─ ShinL
//            └ ThighR ─ ShinR
//
// Parts carry no colliders: hits are tested against the capsules in Hurtboxes, added here too.
using UnityEngine;

namespace Combat
{
    [System.Serializable]
    public class BodyPalette
    {
        public Material head, visor, neck, chest, pelvis, upperArm, forearm, hand, thigh, shin, foot;
        public Material blade, guard, grip;
    }

    public static class PrimitiveBody
    {
        // heights at scale 1 (metres above the feet)
        public const float HipsHeight = 0.96f;
        public const float PivotHeight = 0.55f;

        /// <summary>Blade starts this far along the socket's +Z (just past the guard).</summary>
        public const float BladeStart = 0.11f;

        /// <param name="bladeLength">sword blade length at scale 1 (0 = no sword)</param>
        /// <param name="bladeWidth">sword blade width at scale 1</param>
        public static BodyRig Build(Transform root, BodyPalette p, float scale = 1f, float bladeLength = 0.86f, float bladeWidth = 0.055f)
        {
            var rig = root.gameObject.AddComponent<BodyRig>();
            int layer = root.gameObject.layer;

            var body = Joint("Body", root, new Vector3(0, PivotHeight * scale, 0), layer);
            body.localScale = Vector3.one * scale;
            rig.pivot = body;

            // ---- torso
            var hips = Joint("Hips", body, new Vector3(0, HipsHeight - PivotHeight, 0), layer);
            Part("Pelvis", PrimitiveType.Cube, hips, new Vector3(0, -0.02f, 0), new Vector3(0.34f, 0.16f, 0.20f), p.pelvis);

            var spine = Joint("Spine", hips, new Vector3(0, 0.08f, 0), layer);
            Part("Chest", PrimitiveType.Cube, spine, new Vector3(0, 0.25f, 0), new Vector3(0.40f, 0.46f, 0.22f), p.chest);

            var head = Joint("Head", spine, new Vector3(0, 0.50f, 0), layer);
            Part("Neck", PrimitiveType.Cylinder, head, new Vector3(0, 0.03f, 0), new Vector3(0.09f, 0.04f, 0.09f), p.neck);
            Part("Skull", PrimitiveType.Sphere, head, new Vector3(0, 0.16f, 0), Vector3.one * 0.25f, p.head);
            Part("Visor", PrimitiveType.Cube, head, new Vector3(0, 0.18f, 0.11f), new Vector3(0.17f, 0.04f, 0.04f), p.visor);  // shows where the face is

            // ---- arms (left = -X; Unity is left-handed, +X is the character's right)
            var armL = Arm("L", spine, -1f, p, layer, out _);
            var armR = Arm("R", spine, +1f, p, layer, out var handR);

            // ---- legs
            var legL = Leg("L", hips, -1f, p, layer);
            var legR = Leg("R", hips, +1f, p, layer);

            // ---- weapon: blade along the socket's +Z, tilted 60 degrees towards the forearm's line,
            // so the blade roughly extends the arm (30 degrees ahead of it) and swings with it
            var socket = Joint("WeaponSocket", handR, Vector3.zero, layer);
            socket.localRotation = Quaternion.Euler(60f, 0f, 0f);
            rig.weaponSocket = socket;
            if (bladeLength > 0f)
            {
                // bigger blades get a longer grip, a wider guard and a pommel
                float k = Mathf.Max(1f, bladeLength / 0.86f);
                var swordRoot = Joint("Sword", socket, Vector3.zero, layer);
                Part("Grip", PrimitiveType.Cylinder, swordRoot, new Vector3(0, 0, -0.04f * (k - 1f)), new Vector3(0.035f * k, 0.08f * k, 0.035f * k), p.grip, Quaternion.Euler(90f, 0f, 0f));
                if (k > 1.01f) Part("Pommel", PrimitiveType.Sphere, swordRoot, new Vector3(0, 0, -0.08f * k - 0.02f), Vector3.one * 0.06f * k, p.guard);
                Part("Guard", PrimitiveType.Cube, swordRoot, new Vector3(0, 0, 0.09f), new Vector3(0.20f * k, 0.035f * k, 0.045f * k), p.guard);
                Part("Blade", PrimitiveType.Cube, swordRoot, new Vector3(0, 0, BladeStart + bladeLength / 2f),
                     new Vector3(bladeWidth, 0.014f * Mathf.Sqrt(k), bladeLength), p.blade);
            }

            rig.bones[(int)Bone.Hips] = hips;
            rig.bones[(int)Bone.Spine] = spine;
            rig.bones[(int)Bone.Head] = head;
            rig.bones[(int)Bone.UpperArmL] = armL.upper;
            rig.bones[(int)Bone.LowerArmL] = armL.lower;
            rig.bones[(int)Bone.UpperArmR] = armR.upper;
            rig.bones[(int)Bone.LowerArmR] = armR.lower;
            rig.bones[(int)Bone.ThighL] = legL.upper;
            rig.bones[(int)Bone.ShinL] = legL.lower;
            rig.bones[(int)Bone.ThighR] = legR.upper;
            rig.bones[(int)Bone.ShinR] = legR.lower;
            rig.CaptureRest();

            // ---- hurt capsules, one per bone, roughly wrapping each part (bone space, scale 1)
            var hurt = root.gameObject.AddComponent<Hurtboxes>();
            HurtCapsule C(Bone b, Vector3 a, Vector3 e, float r) => new(rig[b], b, a, e, r);
            hurt.capsules = new[]
            {
                C(Bone.Hips, new Vector3(-0.09f, -0.02f, 0f), new Vector3(0.09f, -0.02f, 0f), 0.10f),
                C(Bone.Spine, new Vector3(0f, 0.12f, 0f), new Vector3(0f, 0.38f, 0f), 0.17f),
                C(Bone.Head, new Vector3(0f, 0.16f, 0f), new Vector3(0f, 0.16f, 0f), 0.14f),
                C(Bone.UpperArmL, new Vector3(0f, -0.03f, 0f), new Vector3(0f, -0.27f, 0f), 0.06f),
                C(Bone.LowerArmL, new Vector3(0f, -0.03f, 0f), new Vector3(0f, -0.29f, 0f), 0.055f),
                C(Bone.UpperArmR, new Vector3(0f, -0.03f, 0f), new Vector3(0f, -0.27f, 0f), 0.06f),
                C(Bone.LowerArmR, new Vector3(0f, -0.03f, 0f), new Vector3(0f, -0.29f, 0f), 0.055f),
                C(Bone.ThighL, new Vector3(0f, -0.04f, 0f), new Vector3(0f, -0.40f, 0f), 0.08f),
                C(Bone.ShinL, new Vector3(0f, -0.04f, 0f), new Vector3(0f, -0.44f, 0.03f), 0.065f),
                C(Bone.ThighR, new Vector3(0f, -0.04f, 0f), new Vector3(0f, -0.40f, 0f), 0.08f),
                C(Bone.ShinR, new Vector3(0f, -0.04f, 0f), new Vector3(0f, -0.44f, 0.03f), 0.065f),
            };
            hurt.boundHeight = 0.9f * scale;
            hurt.boundRadius = 1.3f * scale;
            hurt.topHeight = 2.15f * scale;
            return rig;
        }

        struct Limb { public Transform upper, lower; }

        static Limb Arm(string side, Transform spine, float sx, BodyPalette p, int layer, out Transform hand)
        {
            var upper = Joint("UpperArm" + side, spine, new Vector3(0.265f * sx, 0.44f, 0), layer);
            Capsule("UpperArm", upper, 0.30f, 0.055f, p.upperArm);
            var lower = Joint("LowerArm" + side, upper, new Vector3(0, -0.29f, 0), layer);
            Capsule("Forearm", lower, 0.27f, 0.048f, p.forearm);
            hand = Joint("Hand" + side, lower, new Vector3(0, -0.29f, 0), layer);
            Part("Fist", PrimitiveType.Sphere, hand, Vector3.zero, Vector3.one * 0.10f, p.hand);
            return new Limb { upper = upper, lower = lower };
        }

        static Limb Leg(string side, Transform hips, float sx, BodyPalette p, int layer)
        {
            var upper = Joint("Thigh" + side, hips, new Vector3(0.11f * sx, -0.05f, 0), layer);
            Capsule("Thigh", upper, 0.44f, 0.075f, p.thigh);
            var lower = Joint("Shin" + side, upper, new Vector3(0, -0.42f, 0), layer);
            Capsule("Shin", lower, 0.42f, 0.06f, p.shin);
            Part("Foot", PrimitiveType.Cube, lower, new Vector3(0, -0.45f, 0.05f), new Vector3(0.11f, 0.08f, 0.24f), p.foot);
            return new Limb { upper = upper, lower = lower };
        }

        // capsule hanging straight down from its joint (the primitive is 2 tall and 1 wide along Y)
        static void Capsule(string name, Transform joint, float length, float radius, Material m)
            => Part(name, PrimitiveType.Capsule, joint, new Vector3(0, -length / 2f, 0),
                    new Vector3(radius * 2f, length / 2f, radius * 2f), m);

        internal static Transform Joint(string name, Transform parent, Vector3 localPos, int layer)
        {
            var go = new GameObject(name) { layer = layer };
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            return go.transform;
        }

        internal static Transform Part(string name, PrimitiveType type, Transform parent, Vector3 localPos, Vector3 localScale, Material m, Quaternion? rot = null)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.layer = parent.gameObject.layer;
            var col = go.GetComponent<Collider>();
            if (Application.isPlaying) Object.Destroy(col); else Object.DestroyImmediate(col);
            var t = go.transform;
            t.SetParent(parent, false);
            t.localPosition = localPos;
            t.localRotation = rot ?? Quaternion.identity;
            t.localScale = localScale;
            if (m) go.GetComponent<MeshRenderer>().sharedMaterial = m;
            return t;
        }
    }
}

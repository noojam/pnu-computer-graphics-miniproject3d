// Builds the four-legged monster out of primitive shapes: a heavy horned beast, about 2.4 m tall
// at the shoulder and 7.5 m from snout to tail tip. Every movable part hangs from a joint at its
// pivot, like the humanoid body.
//
//   Root (at the ground, between the legs)
//   └ Body (pivot: rear up, lean, spin, leap)
//     └ Torso ─ Neck ─ Head ─ Jaw
//             ├ FrontUpperL/R ─ FrontLowerL/R (paws, claws)
//             ├ HindUpperL/R ─ HindLowerL/R
//             └ Tail0 ─ Tail1 ─ Tail2 ─ Tail3
using UnityEngine;

namespace Combat
{
    [System.Serializable]
    public class BeastPalette
    {
        public Material main, dark, belly, head, jaw, spikes, horn, claw, teeth, eye;
    }

    public static class BeastBody
    {
        public const float PivotHeight = 1.7f;

        // hitbox indices: an attack's hitboxMask uses bit (1 << index)
        public const int Jaw = 0, ClawL = 1, ClawR = 2, Tail1 = 3, Tail2 = 4, Tail3 = 5, BodyBox = 6, Shockwave = 7, Roar = 8, Pulse = 9,
                         Gaze = 10, Crash = 11;
        public static readonly Vector3 ShockwaveCentre = new(0f, 0.3f, 2.4f);   // root space, in front of the chest
        public const float ShockwaveRadius = 3.0f;
        public const float RoarRadius = 5.0f;
        public const float PulseRadius = 5.2f;   // the enraged Dread Pulse, all around it
        public const float CrashRadius = 3.6f;   // landing from flight, all around it
        // the Dread Gaze beam, in the body pivot's space (so it swings with the body's turn): from the
        // eyes, slanting down to just above the ground 13.5 m ahead. It passes over the head of anyone
        // closer than ~6 m: get under it, or roll through it
        public static readonly Vector3 GazeFrom = new(0f, 1.0f, 3.0f), GazeTo = new(0f, -1.35f, 13.5f);
        public const float GazeRadius = 0.45f;

        public static int Mask(params int[] boxes)
        {
            int m = 0;
            foreach (var b in boxes) m |= 1 << b;
            return m;
        }

        public static BeastRig Build(Transform root, BeastPalette p)
        {
            var rig = root.gameObject.AddComponent<BeastRig>();
            int layer = root.gameObject.layer;
            Transform J(string n, Transform parent, Vector3 pos, Vector3 euler = default)
            {
                var t = PrimitiveBody.Joint(n, parent, pos, layer);
                t.localRotation = Quaternion.Euler(euler);
                return t;
            }
            Transform P(string n, PrimitiveType type, Transform parent, Vector3 pos, Vector3 size, Material m, Vector3 euler = default)
                => PrimitiveBody.Part(n, type, parent, pos, size, m, Quaternion.Euler(euler));

            var body = J("Body", root, new Vector3(0f, PivotHeight, 0f));
            rig.pivot = body;

            // ---- torso: ribcage, haunch, belly, a row of back spikes
            var torso = J("Torso", body, Vector3.zero);
            P("Ribcage", PrimitiveType.Cube, torso, new Vector3(0f, 0.1f, 0.45f), new Vector3(1.7f, 1.45f, 2.0f), p.main);
            P("Haunch", PrimitiveType.Cube, torso, new Vector3(0f, 0f, -1.05f), new Vector3(1.45f, 1.25f, 1.5f), p.dark);
            P("Belly", PrimitiveType.Cube, torso, new Vector3(0f, -0.55f, 0f), new Vector3(1.2f, 0.35f, 2.6f), p.belly);
            for (int k = 0; k < 5; k++)
            {
                float z = 1.15f - 0.55f * k;
                float y = z > -0.1f ? 0.95f : 0.75f;
                P("Spike" + k, PrimitiveType.Cube, torso, new Vector3(0f, y, z), new Vector3(0.2f, 0.65f - 0.07f * k, 0.2f), p.spikes, new Vector3(-30f, 0f, 0f));
            }

            // ---- neck and head: horns, glowing eyes, fangs, a hinged jaw
            var neck = J("Neck", torso, new Vector3(0f, 0.35f, 1.4f), new Vector3(-30f, 0f, 0f));
            P("NeckFlesh", PrimitiveType.Capsule, neck, new Vector3(0f, 0f, 0.45f), new Vector3(0.8f, 0.55f, 0.8f), p.main, new Vector3(90f, 0f, 0f));
            var head = J("Head", neck, new Vector3(0f, 0f, 0.9f), new Vector3(30f, 0f, 0f));
            P("Skull", PrimitiveType.Cube, head, new Vector3(0f, 0.08f, 0.45f), new Vector3(0.95f, 0.65f, 1.1f), p.head);
            P("Brow", PrimitiveType.Cube, head, new Vector3(0f, 0.4f, 0.5f), new Vector3(1.05f, 0.16f, 0.55f), p.dark);
            P("HornL", PrimitiveType.Cylinder, head, new Vector3(-0.38f, 0.58f, 0.1f), new Vector3(0.14f, 0.45f, 0.14f), p.horn, new Vector3(-55f, 0f, 25f));
            P("HornR", PrimitiveType.Cylinder, head, new Vector3(0.38f, 0.58f, 0.1f), new Vector3(0.14f, 0.45f, 0.14f), p.horn, new Vector3(-55f, 0f, -25f));
            var eyeL = P("EyeL", PrimitiveType.Sphere, head, new Vector3(-0.3f, 0.24f, 0.98f), Vector3.one * 0.17f, p.eye);
            var eyeR = P("EyeR", PrimitiveType.Sphere, head, new Vector3(0.3f, 0.24f, 0.98f), Vector3.one * 0.17f, p.eye);
            rig.eyes = new[] { eyeL.GetComponent<Renderer>(), eyeR.GetComponent<Renderer>() };
            foreach (float x in new[] { -0.3f, -0.1f, 0.1f, 0.3f })
                P("Fang", PrimitiveType.Cube, head, new Vector3(x, -0.3f, 0.92f), new Vector3(0.07f, 0.17f, 0.07f), p.teeth);
            var jaw = J("Jaw", head, new Vector3(0f, -0.2f, 0.15f));
            P("JawBone", PrimitiveType.Cube, jaw, new Vector3(0f, -0.1f, 0.45f), new Vector3(0.82f, 0.2f, 0.95f), p.jaw);
            foreach (float x in new[] { -0.25f, 0.25f })
                P("LowerFang", PrimitiveType.Cube, jaw, new Vector3(x, 0.05f, 0.82f), new Vector3(0.07f, 0.14f, 0.07f), p.teeth);

            // ---- legs (front: shoulders 1.45 m up; hind: hips 1.5 m up; paws end at the ground)
            Leg("Front", "L", torso, new Vector3(-0.9f, -0.25f, 1.0f), 0.24f, 0.19f, 0.7f, 0.65f, new Vector3(0.5f, 0.2f, 0.62f), true, p, out var fuL, out var flL);
            Leg("Front", "R", torso, new Vector3(0.9f, -0.25f, 1.0f), 0.24f, 0.19f, 0.7f, 0.65f, new Vector3(0.5f, 0.2f, 0.62f), true, p, out var fuR, out var flR);
            Leg("Hind", "L", torso, new Vector3(-0.78f, -0.2f, -1.15f), 0.27f, 0.19f, 0.72f, 0.68f, new Vector3(0.48f, 0.2f, 0.58f), false, p, out var huL, out var hlL);
            Leg("Hind", "R", torso, new Vector3(0.78f, -0.2f, -1.15f), 0.27f, 0.19f, 0.72f, 0.68f, new Vector3(0.48f, 0.2f, 0.58f), false, p, out var huR, out var hlR);

            // ---- tail: four tapering segments, drooping slightly, a spike at the end
            var tails = new Transform[4];
            float[] radius = { 0.3f, 0.24f, 0.18f, 0.13f };
            Transform parentT = torso;
            Vector3 at = new(0f, 0.25f, -1.8f);
            for (int i = 0; i < 4; i++)
            {
                tails[i] = J("Tail" + i, parentT, at, new Vector3(i == 0 ? -12f : -6f, 0f, 0f));
                float r = radius[i];
                P("TailFlesh", PrimitiveType.Capsule, tails[i], new Vector3(0f, 0f, -0.42f), new Vector3(2f * r, 0.45f, 2f * r), i % 2 == 0 ? p.main : p.dark, new Vector3(90f, 0f, 0f));
                parentT = tails[i];
                at = new Vector3(0f, 0f, -0.78f);
            }
            P("TailSpike", PrimitiveType.Cube, tails[3], new Vector3(0f, 0f, -0.95f), new Vector3(0.14f, 0.14f, 0.5f), p.spikes);
            P("TailFin", PrimitiveType.Cube, tails[3], new Vector3(0f, 0f, -0.8f), new Vector3(0.6f, 0.06f, 0.3f), p.spikes, new Vector3(0f, 45f, 0f));

            rig.parts = new[] { torso, neck, head, jaw, fuL, flL, fuR, flR, huL, hlL, huR, hlR, tails[0], tails[1], tails[2], tails[3] };
            rig.CaptureRest();

            // ---- hurt capsules
            var hurt = root.gameObject.AddComponent<Hurtboxes>();
            HurtCapsule C(string label, BeastPart part, Vector3 a, Vector3 b, float r) => new(label, rig[part], a, b, r);
            hurt.capsules = new[]
            {
                C("Body", BeastPart.Torso, new Vector3(0f, 0.1f, -0.2f), new Vector3(0f, 0.1f, 1.0f), 0.78f),
                C("Haunch", BeastPart.Torso, new Vector3(0f, 0f, -1.5f), new Vector3(0f, 0f, -0.7f), 0.66f),
                C("Neck", BeastPart.Neck, new Vector3(0f, 0f, 0.1f), new Vector3(0f, 0f, 0.8f), 0.4f),
                C("Head", BeastPart.Head, new Vector3(0f, 0.05f, 0.2f), new Vector3(0f, 0.05f, 0.85f), 0.45f),
                C("Front leg", BeastPart.FrontUpperL, new Vector3(0f, -0.05f, 0f), new Vector3(0f, -0.65f, 0f), 0.25f),
                C("Front paw", BeastPart.FrontLowerL, new Vector3(0f, -0.05f, 0f), new Vector3(0f, -0.62f, 0.1f), 0.22f),
                C("Front leg", BeastPart.FrontUpperR, new Vector3(0f, -0.05f, 0f), new Vector3(0f, -0.65f, 0f), 0.25f),
                C("Front paw", BeastPart.FrontLowerR, new Vector3(0f, -0.05f, 0f), new Vector3(0f, -0.62f, 0.1f), 0.22f),
                C("Hind leg", BeastPart.HindUpperL, new Vector3(0f, -0.05f, 0f), new Vector3(0f, -0.68f, 0f), 0.28f),
                C("Hind paw", BeastPart.HindLowerL, new Vector3(0f, -0.05f, 0f), new Vector3(0f, -0.64f, 0.1f), 0.22f),
                C("Hind leg", BeastPart.HindUpperR, new Vector3(0f, -0.05f, 0f), new Vector3(0f, -0.68f, 0f), 0.28f),
                C("Hind paw", BeastPart.HindLowerR, new Vector3(0f, -0.05f, 0f), new Vector3(0f, -0.64f, 0.1f), 0.22f),
                C("Tail", BeastPart.Tail0, new Vector3(0f, 0f, -0.05f), new Vector3(0f, 0f, -0.7f), 0.3f),
                C("Tail", BeastPart.Tail1, new Vector3(0f, 0f, -0.05f), new Vector3(0f, 0f, -0.7f), 0.24f),
                C("Tail", BeastPart.Tail2, new Vector3(0f, 0f, -0.05f), new Vector3(0f, 0f, -0.7f), 0.18f),
            };
            hurt.boundHeight = 1.6f;
            hurt.boundRadius = 4.6f;
            hurt.topHeight = 3.4f;
            return rig;
        }

        // where the extra eyes of the worry monster open: part, position and outward direction in part space, size
        static readonly (BeastPart part, Vector3 pos, Vector3 normal, float size)[] EyeSpots =
        {
            (BeastPart.Torso, new Vector3(-0.86f, 0.35f, 1.0f), Vector3.left, 0.30f),
            (BeastPart.Torso, new Vector3(0.86f, 0.3f, 0.9f), Vector3.right, 0.26f),
            (BeastPart.Torso, new Vector3(-0.86f, -0.1f, 0.35f), Vector3.left, 0.2f),
            (BeastPart.Torso, new Vector3(0.86f, 0.05f, 0.25f), Vector3.right, 0.32f),
            (BeastPart.Torso, new Vector3(-0.86f, 0.45f, -0.1f), Vector3.left, 0.18f),
            (BeastPart.Torso, new Vector3(0.86f, 0.5f, -0.2f), Vector3.right, 0.2f),
            (BeastPart.Torso, new Vector3(-0.73f, 0.2f, -0.95f), Vector3.left, 0.24f),
            (BeastPart.Torso, new Vector3(0.73f, 0.1f, -1.2f), Vector3.right, 0.22f),
            (BeastPart.Torso, new Vector3(0.36f, 0.83f, 0.75f), new Vector3(0.3f, 1f, 0.2f), 0.22f),
            (BeastPart.Torso, new Vector3(-0.38f, 0.83f, 0.2f), new Vector3(-0.3f, 1f, 0f), 0.2f),
            (BeastPart.Torso, new Vector3(0.3f, 0.63f, -1.3f), new Vector3(0.2f, 1f, -0.2f), 0.18f),
            (BeastPart.Head, new Vector3(-0.22f, 0.4f, 0.78f), new Vector3(-0.2f, 0.2f, 1f), 0.1f),
            (BeastPart.Head, new Vector3(0.22f, 0.4f, 0.78f), new Vector3(0.2f, 0.2f, 1f), 0.1f),
            (BeastPart.Head, new Vector3(0f, 0.49f, 0.62f), new Vector3(0f, 1f, 0.6f), 0.13f),
            (BeastPart.Neck, new Vector3(0.38f, 0.1f, 0.45f), new Vector3(1f, 0.3f, 0f), 0.16f),
            (BeastPart.Neck, new Vector3(-0.36f, 0.15f, 0.6f), new Vector3(-1f, 0.4f, 0f), 0.14f),
            (BeastPart.Tail0, new Vector3(0f, 0.29f, -0.4f), Vector3.up, 0.14f),
            (BeastPart.Tail1, new Vector3(0.23f, 0.05f, -0.4f), Vector3.right, 0.12f),
        };

        /// <summary>Eyes all over the body (the worry monster): a joint per eye (local +Z = gaze, for
        /// WatchingEyes to turn and blink) holding a glowing eyeball and a slit pupil.
        /// Returns the joints; the eyeballs are added to eyeballs (they flash on a windup).</summary>
        public static Transform[] AddEyes(BeastRig rig, Material eyeball, Material pupil, System.Collections.Generic.List<Renderer> eyeballs)
        {
            var joints = new Transform[EyeSpots.Length];
            for (int i = 0; i < EyeSpots.Length; i++)
            {
                var (part, pos, normal, spotSize) = EyeSpots[i];
                float size = spotSize * 1.5f;   // read from across the room
                var j = PrimitiveBody.Joint("Eye" + i, rig[part], pos, rig[part].gameObject.layer);
                Vector3 n = normal.normalized;
                j.localRotation = Quaternion.LookRotation(n, Mathf.Abs(n.y) > 0.9f ? Vector3.forward : Vector3.up);
                var ball = PrimitiveBody.Part("Eyeball", PrimitiveType.Sphere, j, new Vector3(0f, 0f, -0.2f * size), Vector3.one * size, eyeball);
                PrimitiveBody.Part("Pupil", PrimitiveType.Cube, j, new Vector3(0f, 0f, 0.3f * size), new Vector3(0.16f * size, 0.7f * size, 0.1f * size), pupil);
                eyeballs.Add(ball.GetComponent<Renderer>());
                joints[i] = j;
            }
            return joints;
        }

        /// <summary>The beast's attack hitboxes, in the index order of the constants above.</summary>
        public static Hitbox[] Hitboxes(BeastRig rig, Transform root) => new[]
        {
            new Hitbox("Jaw", rig[BeastPart.Head], new Vector3(0f, -0.15f, 0.45f), new Vector3(0f, -0.15f, 1.25f), 0.45f),
            new Hitbox("Left claw", rig[BeastPart.FrontLowerL], new Vector3(0f, -0.45f, 0.1f), new Vector3(0f, -0.75f, 0.55f), 0.35f),
            new Hitbox("Right claw", rig[BeastPart.FrontLowerR], new Vector3(0f, -0.45f, 0.1f), new Vector3(0f, -0.75f, 0.55f), 0.35f),
            new Hitbox("Tail", rig[BeastPart.Tail1], new Vector3(0f, 0f, -0.05f), new Vector3(0f, 0f, -0.75f), 0.3f),
            new Hitbox("Tail", rig[BeastPart.Tail2], new Vector3(0f, 0f, -0.05f), new Vector3(0f, 0f, -0.75f), 0.26f),
            new Hitbox("Tail tip", rig[BeastPart.Tail3], new Vector3(0f, 0f, 0f), new Vector3(0f, 0f, -1.15f), 0.24f),
            new Hitbox("Body", rig[BeastPart.Torso], new Vector3(0f, 0f, -1.0f), new Vector3(0f, 0f, 1.4f), 1.0f),
            new Hitbox("Shockwave", root, ShockwaveCentre, ShockwaveCentre, ShockwaveRadius),
            new Hitbox("Roar", root, new Vector3(0f, 1f, 0f), new Vector3(0f, 1f, 0f), RoarRadius),
            new Hitbox("Dread pulse", root, new Vector3(0f, 0.5f, 0f), new Vector3(0f, 0.5f, 0f), PulseRadius),
            new Hitbox("Dread gaze", rig.pivot, GazeFrom, GazeTo, GazeRadius),
            new Hitbox("Crash landing", root, new Vector3(0f, 0.5f, 0f), new Vector3(0f, 0.5f, 0f), CrashRadius),
        };

        /// <summary>Bat-like wings on the shoulders, each a joint holding an arm bone, two finger struts,
        /// a membrane and a pair of glowing eyes. Built spread (pointing straight out); BeastWings folds them.</summary>
        public static (Transform left, Transform right) AddWings(BeastRig rig, Material bone, Material membrane, Material eye,
                                                                 System.Collections.Generic.List<Renderer> eyeballs)
        {
            Transform Wing(float side)
            {
                var torso = rig[BeastPart.Torso];
                var j = PrimitiveBody.Joint(side < 0f ? "WingL" : "WingR", torso, new Vector3(0.62f * side, 0.78f, 0.7f), torso.gameObject.layer);
                Transform P(string n, PrimitiveType t, Vector3 pos, Vector3 size, Material m, Vector3 euler = default) =>
                    PrimitiveBody.Part(n, t, j, new Vector3(pos.x * side, pos.y, pos.z), size, m, Quaternion.Euler(euler.x, euler.y * side, euler.z * side));
                P("WingArm", PrimitiveType.Capsule, new Vector3(1.45f, 0f, 0f), new Vector3(0.17f, 1.45f, 0.17f), bone, new Vector3(0f, 0f, 90f));
                P("WingFinger", PrimitiveType.Cube, new Vector3(1.05f, 0f, -0.8f), new Vector3(0.07f, 0.07f, 1.6f), bone, new Vector3(0f, -22f, 0f));
                P("WingFinger", PrimitiveType.Cube, new Vector3(2.1f, 0f, -0.65f), new Vector3(0.07f, 0.07f, 1.35f), bone, new Vector3(0f, -12f, 0f));
                P("WingClaw", PrimitiveType.Cube, new Vector3(2.95f, 0.02f, 0.05f), new Vector3(0.3f, 0.09f, 0.09f), bone);
                P("Membrane", PrimitiveType.Cube, new Vector3(1.5f, 0f, -0.78f), new Vector3(2.9f, 0.035f, 1.5f), membrane);
                P("Membrane", PrimitiveType.Cube, new Vector3(0.75f, 0f, -1.55f), new Vector3(1.4f, 0.03f, 0.6f), membrane, new Vector3(0f, 18f, 0f));
                foreach (var (pos, size) in new[] { (new Vector3(1.0f, 0.04f, -0.7f), 0.34f), (new Vector3(2.0f, 0.04f, -0.55f), 0.26f) })
                    eyeballs.Add(P("WingEye", PrimitiveType.Sphere, pos, new Vector3(size, 0.12f, size), eye).GetComponent<Renderer>());
                return j;
            }
            return (Wing(-1f), Wing(1f));
        }

        static void Leg(string end, string side, Transform torso, Vector3 hip, float rUpper, float rLower, float upperLen, float pawDrop,
                        Vector3 pawSize, bool claws, BeastPalette p, out Transform upper, out Transform lower)
        {
            int layer = torso.gameObject.layer;
            upper = PrimitiveBody.Joint(end + "Upper" + side, torso, hip, layer);
            PrimitiveBody.Part("Thigh", PrimitiveType.Capsule, upper, new Vector3(0f, -upperLen * 0.55f, 0f),
                               new Vector3(2f * rUpper, upperLen * 0.55f, 2f * rUpper), p.main);
            lower = PrimitiveBody.Joint(end + "Lower" + side, upper, new Vector3(0f, -upperLen, 0f), layer);
            PrimitiveBody.Part("Shin", PrimitiveType.Capsule, lower, new Vector3(0f, -pawDrop * 0.5f, 0f),
                               new Vector3(2f * rLower, pawDrop * 0.5f, 2f * rLower), p.dark);
            PrimitiveBody.Part("Paw", PrimitiveType.Cube, lower, new Vector3(0f, -pawDrop, 0.12f), pawSize, p.dark);
            if (!claws) return;
            foreach (float x in new[] { -0.15f, 0f, 0.15f })
                PrimitiveBody.Part("Claw", PrimitiveType.Cube, lower, new Vector3(x, -pawDrop - 0.02f, 0.5f), new Vector3(0.08f, 0.08f, 0.3f), p.claw, Quaternion.Euler(20f, 0f, 0f));
        }
    }
}

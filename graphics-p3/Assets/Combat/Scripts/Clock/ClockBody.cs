// Builds the Deadline Clock out of primitive shapes: a giant red alarm clock, 3.6 m tall, standing
// on two stubby legs. Its hands are its weapons: they grow and swing out of the face.
//
//   Root (at the ground, between the feet)
//   └ Body (pivot: the middle of the face, 2 m up; tips, leans, spins, waddles)
//     ├ case, brass bezel, cream face, 12 hour marks
//     ├ MinuteHand / HourHand / SecondHand  joints at the centre of the face, hand along local +Y,
//     │                                     turned about local +Z (clockwise from 12 seen from the front)
//     ├ BellL / BellR, Hammer (rings between the bells)
//     └ LegL / LegR (feet on the ground)
using UnityEngine;

namespace Combat
{
    [System.Serializable]
    public class ClockPalette
    {
        public Material casing, brass, face, ink, red, foot;
    }

    public static class ClockBody
    {
        public const float PivotHeight = 2.0f;
        public const float Radius = 1.4f;

        // hitbox indices: an attack's hitboxMask uses bit (1 << index)
        public const int MinuteHand = 0, HourHand = 1, BodySlam = 2, Blast = 3;
        public const float MinuteLength = 1.1f, HourLength = 0.72f;
        public const float BlastRadius = 4.0f;

        public static ClockRig Build(Transform root, ClockPalette p)
        {
            var rig = root.gameObject.AddComponent<ClockRig>();
            int layer = root.gameObject.layer;
            Transform J(string n, Transform parent, Vector3 pos, Vector3 euler = default)
            {
                var t = PrimitiveBody.Joint(n, parent, pos, layer);
                t.localRotation = Quaternion.Euler(euler);
                return t;
            }
            Transform P(string n, PrimitiveType type, Transform parent, Vector3 pos, Vector3 size, Material m, Vector3 euler = default)
                => PrimitiveBody.Part(n, type, parent, pos, size, m, Quaternion.Euler(euler));
            var facing = new Vector3(90f, 0f, 0f);   // a cylinder's axis turned to point forward

            var body = J("Body", root, new Vector3(0f, PivotHeight, 0f));
            rig.body = body;
            rig.bodyRest = body.localPosition;

            // ---- the drum: red case, brass bezel, cream face, hour marks (12 o'clock in red)
            P("Case", PrimitiveType.Cylinder, body, new Vector3(0f, 0f, -0.02f), new Vector3(2f * Radius, 0.45f, 2f * Radius), p.casing, facing);
            P("Back", PrimitiveType.Cylinder, body, new Vector3(0f, 0f, -0.5f), new Vector3(2f * Radius - 0.3f, 0.06f, 2f * Radius - 0.3f), p.brass, facing);
            P("Bezel", PrimitiveType.Cylinder, body, new Vector3(0f, 0f, 0.44f), new Vector3(2f * Radius + 0.12f, 0.05f, 2f * Radius + 0.12f), p.brass, facing);
            rig.face = P("Face", PrimitiveType.Cylinder, body, new Vector3(0f, 0f, 0.47f), new Vector3(2f * Radius - 0.22f, 0.025f, 2f * Radius - 0.22f), p.face, facing).GetComponent<Renderer>();
            rig.marks = new Renderer[12];
            for (int h = 0; h < 12; h++)
            {
                var rot = Quaternion.AngleAxis(h * 30f, Vector3.forward);
                bool major = h % 3 == 0;
                var mark = PrimitiveBody.Part("Mark" + h, PrimitiveType.Cube, body, rot * new Vector3(0f, 1.02f, 0f) + new Vector3(0f, 0f, 0.5f),
                    new Vector3(major ? 0.1f : 0.055f, major ? 0.24f : 0.14f, 0.03f), h == 0 ? p.red : p.ink, rot);
                rig.marks[h] = mark.GetComponent<Renderer>();
            }

            // ---- hands (their joints sit at the centre of the face; the brain grows them into blades)
            rig.hourHand = J("HourHand", body, new Vector3(0f, 0f, 0.51f));
            P("Hand", PrimitiveType.Cube, rig.hourHand, new Vector3(0f, HourLength * 0.42f, 0f), new Vector3(0.14f, HourLength * 0.96f, 0.03f), p.ink);
            P("Tip", PrimitiveType.Cube, rig.hourHand, new Vector3(0f, HourLength * 0.92f, 0f), new Vector3(0.16f, 0.16f, 0.03f), p.ink, new Vector3(0f, 0f, 45f));
            rig.minuteHand = J("MinuteHand", body, new Vector3(0f, 0f, 0.54f));
            P("Hand", PrimitiveType.Cube, rig.minuteHand, new Vector3(0f, MinuteLength * 0.45f, 0f), new Vector3(0.09f, MinuteLength * 0.98f, 0.025f), p.ink);
            P("Tip", PrimitiveType.Cube, rig.minuteHand, new Vector3(0f, MinuteLength * 0.95f, 0f), new Vector3(0.11f, 0.11f, 0.025f), p.ink, new Vector3(0f, 0f, 45f));
            rig.secondHand = J("SecondHand", body, new Vector3(0f, 0f, 0.57f));
            P("Hand", PrimitiveType.Cube, rig.secondHand, new Vector3(0f, 0.42f, 0f), new Vector3(0.025f, 1.18f, 0.015f), p.red);
            P("Cap", PrimitiveType.Sphere, body, new Vector3(0f, 0f, 0.58f), Vector3.one * 0.17f, p.brass);

            // ---- bells on top, tilted outwards, and the hammer that rings them
            rig.bellL = J("BellL", body, new Vector3(-0.72f, 1.2f, -0.05f), new Vector3(0f, 0f, 32f));
            rig.bellR = J("BellR", body, new Vector3(0.72f, 1.2f, -0.05f), new Vector3(0f, 0f, -32f));
            foreach (var bell in new[] { rig.bellL, rig.bellR })
            {
                P("Bell", PrimitiveType.Sphere, bell, new Vector3(0f, 0.32f, 0f), new Vector3(0.9f, 0.78f, 0.9f), p.brass);
                P("Rim", PrimitiveType.Cylinder, bell, new Vector3(0f, 0.04f, 0f), new Vector3(0.86f, 0.03f, 0.86f), p.brass);
                P("Knob", PrimitiveType.Sphere, bell, new Vector3(0f, 0.74f, 0f), Vector3.one * 0.14f, p.ink);
            }
            rig.hammer = J("Hammer", body, new Vector3(0f, 1.3f, -0.05f));
            P("Stem", PrimitiveType.Cube, rig.hammer, new Vector3(0f, 0.25f, 0f), new Vector3(0.06f, 0.5f, 0.06f), p.ink);
            P("Head", PrimitiveType.Sphere, rig.hammer, new Vector3(0f, 0.52f, 0f), Vector3.one * 0.17f, p.brass);
            P("Crown", PrimitiveType.Cube, body, new Vector3(0f, 1.38f, -0.05f), new Vector3(0.3f, 0.14f, 0.3f), p.brass);

            // ---- stubby legs and round feet
            rig.legL = J("LegL", body, new Vector3(-0.7f, -1.2f, 0f));
            rig.legR = J("LegR", body, new Vector3(0.7f, -1.2f, 0f));
            foreach (var leg in new[] { rig.legL, rig.legR })
            {
                P("Leg", PrimitiveType.Cylinder, leg, new Vector3(0f, -0.32f, 0f), new Vector3(0.16f, 0.32f, 0.16f), p.ink);
                P("Foot", PrimitiveType.Sphere, leg, new Vector3(0f, -0.7f, 0.06f), new Vector3(0.44f, 0.2f, 0.58f), p.foot);
            }

            // ---- hurt capsules: the drum (two fat capsules), bells, legs
            var hurt = root.gameObject.AddComponent<Hurtboxes>();
            hurt.capsules = new[]
            {
                new HurtCapsule("Clock face", body, new Vector3(-0.68f, 0.55f, 0f), new Vector3(0.68f, 0.55f, 0f), 0.85f),
                new HurtCapsule("Clock face", body, new Vector3(-0.68f, -0.55f, 0f), new Vector3(0.68f, -0.55f, 0f), 0.85f),
                new HurtCapsule("Bell", rig.bellL, new Vector3(0f, 0.15f, 0f), new Vector3(0f, 0.45f, 0f), 0.42f),
                new HurtCapsule("Bell", rig.bellR, new Vector3(0f, 0.15f, 0f), new Vector3(0f, 0.45f, 0f), 0.42f),
                new HurtCapsule("Leg", rig.legL, new Vector3(0f, -0.1f, 0f), new Vector3(0f, -0.7f, 0f), 0.24f),
                new HurtCapsule("Leg", rig.legR, new Vector3(0f, -0.1f, 0f), new Vector3(0f, -0.7f, 0f), 0.24f),
            };
            hurt.boundHeight = PivotHeight;
            hurt.boundRadius = 2.6f;
            hurt.topHeight = 3.9f;
            return rig;
        }

        /// <summary>The clock's attack hitboxes, in the index order of the constants above.</summary>
        public static Hitbox[] Hitboxes(ClockRig rig, Transform root) => new[]
        {
            new Hitbox("Minute hand", rig.minuteHand, new Vector3(0f, 0.15f, 0f), new Vector3(0f, MinuteLength, 0f), 0.24f),
            new Hitbox("Hour hand", rig.hourHand, new Vector3(0f, 0.1f, 0f), new Vector3(0f, HourLength, 0f), 0.27f),
            new Hitbox("Clock body", rig.body, new Vector3(-1.0f, 0f, 0.2f), new Vector3(1.0f, 0f, 0.2f), 1.05f),
            new Hitbox("Alarm blast", root, new Vector3(0f, 1f, 0f), new Vector3(0f, 1f, 0f), BlastRadius),
        };
    }
}

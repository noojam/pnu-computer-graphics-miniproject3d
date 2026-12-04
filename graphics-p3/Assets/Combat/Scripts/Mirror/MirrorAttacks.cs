// Mirror Self's attacks: the player's own moves (the same key poses), played back by a chrome copy.
// They are a little slower than the player's, and each is drawn on the ground while it winds up.
//
//   hitboxes   0 the greatsword's blade, 1 the old Mirror Cut line (unused: the cut is now the
//              player's own Space Cut skill), 2 the Shatter blast (all around it), 3 its body
//              (Mirror Dive: it dashes from one wall mirror to another)
namespace Combat
{
    public static class MirrorAttacks
    {
        public const int Blade = 0, Cut = 1, Blast = 2, DashBody = 3;
        public const float DashRadius = 0.85f;
        public const float CutLength = 16f, CutRadius = 0.55f, CutHeight = 0.9f;
        public const float BlastRadius = 4.0f;

        // the player's poses (AttackLibrary): right arm yaw / raise / elbow, torso yaw / lean, stride
        static readonly KeyPose Slash1Raised = new(85f, 72f, 30f, 40f, 0f, 5f), Slash1Follow = new(-50f, 62f, 10f, -35f, 10f, 20f);
        static readonly KeyPose Slash2Raised = new(-60f, 70f, 20f, -40f, 0f, 10f), Slash2Follow = new(80f, 65f, 10f, 35f, 10f, 22f);
        static readonly KeyPose HeavyRaised = new(15f, 170f, 45f, 15f, -14f, 6f), HeavyFollow = new(0f, 38f, 0f, -5f, 30f, 30f);
        static readonly KeyPose JumpRaised = new(0f, 165f, 40f, 0f, -12f, 8f), JumpFollow = new(0f, 24f, 0f, 0f, 28f, 22f);
        static readonly KeyPose CutRaised = new(0f, 178f, 70f, 0f, -22f, 10f), CutFollow = new(0f, 25f, 0f, 0f, 38f, 42f);

        public static AttackData Slash1() => new()
        {
            name = "Mirrored Slash",
            windup = 0.5f, raiseTime = 0.7f, active = 0.14f, recovery = 0.5f, cancelAfter = 0.22f,
            damage = 20f, impact = 1.2f, lunge = 0.9f, hitboxMask = 1 << Blade,
            telegraph = Telegraph.Cone(2.9f, 150f),
            raised = Slash1Raised, follow = Slash1Follow,
        };

        public static AttackData Slash2() => new()
        {
            name = "Mirrored Backhand",
            windup = 0.42f, raiseTime = 0.75f, active = 0.14f, recovery = 0.55f, cancelAfter = 0.25f,
            damage = 22f, impact = 1.3f, lunge = 1.0f, hitboxMask = 1 << Blade,
            telegraph = Telegraph.Cone(2.9f, 150f),
            raised = Slash2Raised, follow = Slash2Follow,
        };

        public static AttackData Heavy() => new()
        {
            name = "Mirrored Cleave",
            windup = 0.95f, raiseTime = 0.6f, active = 0.16f, recovery = 0.75f, cancelAfter = 0.4f,
            damage = 34f, impact = 2.4f, lunge = 1.0f, hitboxMask = 1 << Blade,
            telegraph = Telegraph.Box(3.3f, 1.1f),
            raised = HeavyRaised, follow = HeavyFollow,
        };

        // the jump attack from the ground: a leap onto the player, sword overhead
        public static AttackData Leap() => new()
        {
            name = "Mirrored Leap",
            windup = 0.65f, raiseTime = 0.7f, active = 0.5f, recovery = 0.65f, cancelAfter = 0.65f,
            damage = 30f, impact = 2.0f, lunge = 6f, lungeFrom = 1f, liveFrom = 0.7f, leapHeight = 1.6f,
            hitboxMask = 1 << Blade,
            telegraph = Telegraph.Circle(1.5f, 1.3f, TelegraphAnchor.Landing),
            raised = JumpRaised, follow = JumpFollow,
        };

        // the player's Space Cut, turned on the player (SpaceCutSkill does the cut, the same show as
        // the player's): raised, held... time stops, the world splits along the line it faces.
        // Stops turning for the last quarter of the windup: side-step it, or roll through it.
        public static AttackData MirrorCut() => new()
        {
            name = "Mirror Cut",
            windup = 1.4f, raiseTime = 0.55f, trackUntil = 0.75f, active = 0.1f, recovery = 0.9f, cancelAfter = 0.9f,
            damage = 0f, impact = 0f, lunge = 0.3f, hitboxMask = 0,
            telegraph = Telegraph.Box(30f, 1.5f, 0.4f),
            raised = CutRaised, follow = CutFollow,
        };

        // the player's own cut, taken in and sent straight back (a shorter charge)
        public static AttackData ReflectedCut()
        {
            var a = MirrorCut();
            a.name = "Reflected Space Cut";
            a.windup = 1.05f;
            a.trackUntil = 0.7f;
            return a;
        }

        // Mirror Dive: bursts out of a wall mirror and runs straight through the hall, sword thrust
        // ahead, into the mirror on the far side (the active time is set to the length of the run)
        public static AttackData Dash() => new()
        {
            name = "Mirror Dive",
            windup = 0.06f, raiseTime = 1f, active = 1f, recovery = 0.08f, cancelAfter = 0.08f,
            damage = 28f, impact = 2.2f, lunge = 0f, hitboxMask = (1 << Blade) | (1 << DashBody),
            raised = new KeyPose(5f, 86f, 0f, 12f, 26f, 38f), follow = new KeyPose(5f, 86f, 0f, 12f, 28f, 40f),
        };

        // Relentless Reflection: out of a mirror shard next to the player, a quick slash, gone again
        public static AttackData BlinkSlash() => new()
        {
            name = "Relentless Slash",
            windup = 0.48f, raiseTime = 0.65f, trackUntil = 0.8f, active = 0.14f, recovery = 0.32f, cancelAfter = 0.24f,
            damage = 20f, impact = 1.3f, lunge = 0.8f, hitboxMask = 1 << Blade,
            telegraph = Telegraph.Cone(2.9f, 150f),
            raised = Slash1Raised, follow = Slash1Follow,
        };

        // cracks run all over it: sword up, then slammed into the ground, a blast all around
        public static AttackData Shatter() => new()
        {
            name = "Shatter",
            windup = 1.2f, raiseTime = 0.6f, active = 0.25f, recovery = 1.0f, cancelAfter = 1.0f,
            damage = 14f, impact = 2.6f, lunge = 0f, hitboxMask = 1 << Blast,
            telegraph = Telegraph.Circle(BlastRadius),
            raised = new KeyPose(10f, 175f, 30f, 0f, -20f, 4f), follow = new KeyPose(0f, 20f, 0f, 0f, 40f, 30f),
        };
    }
}

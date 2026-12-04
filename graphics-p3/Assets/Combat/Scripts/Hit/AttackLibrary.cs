// Default attacks. The builder copies them into the components, where they can be tuned in the
// Inspector. KeyPose(armYaw, armRaise, elbow, torsoYaw, torsoLean, stride), all in degrees.
// impact = poise damage (x 25 on the enemy; 80 breaks its poise).
namespace Combat
{
    public static class AttackLibrary
    {
        // ------------------------------------------------------------------ player
        // light 1, forehand: sword cocked out to the right, sweeps across to the left
        public static AttackData PlayerSlash1() => new()
        {
            name = "Slash 1",
            windup = 0.22f, active = 0.12f, recovery = 0.40f, cancelAfter = 0.12f,
            damage = 25f, staminaCost = 16f, lunge = 0.5f, impact = 1f,
            raised = new KeyPose(85f, 72f, 30f, 40f, 0f, 5f),
            follow = new KeyPose(-50f, 62f, 10f, -35f, 10f, 20f),
        };

        // light 2, backhand: arm wound across the chest, sweeps back out to the right
        public static AttackData PlayerSlash2() => new()
        {
            name = "Slash 2",
            windup = 0.20f, active = 0.12f, recovery = 0.45f, cancelAfter = 0.15f,
            damage = 28f, staminaCost = 18f, lunge = 0.6f, impact = 1.2f,
            raised = new KeyPose(-60f, 70f, 20f, -40f, 0f, 10f),
            follow = new KeyPose(80f, 65f, 10f, 35f, 10f, 22f),
        };

        // heavy: big overhead cleave, slow and committed, breaks poise fast
        public static AttackData PlayerHeavy() => new()
        {
            name = "Heavy",
            windup = 0.55f, active = 0.14f, recovery = 0.60f, cancelAfter = 0.30f,
            damage = 50f, staminaCost = 30f, lunge = 0.7f, impact = 2.6f,
            raised = new KeyPose(15f, 170f, 45f, 15f, -14f, 6f),
            follow = new KeyPose(0f, 38f, 0f, -5f, 30f, 30f),
        };

        public static AttackData PlayerJumpAttack() => new()
        {
            name = "Jump Slash",
            windup = 0.32f, raiseTime = 0.65f, active = 0.24f, recovery = 0.42f, cancelAfter = 0.26f,
            damage = 40f, staminaCost = 24f, lunge = 0.45f, lungeFrom = 1f, impact = 2f,
            raised = new KeyPose(0f, 165f, 40f, 0f, -12f, 8f),
            follow = new KeyPose(0f, 24f, 0f, 0f, 28f, 22f),
        };

        // skill: Space Cut - sword raised high and held (the charge), then one vertical cut.
        // No blade hitbox: the cut itself (SpaceCutSkill) does the damage along a plane.
        public static AttackData PlayerSpaceCut() => new()
        {
            name = "Space Cut",
            windup = 0.9f, raiseTime = 0.55f, active = 0.1f, recovery = 0.8f, cancelAfter = 0.8f,
            damage = 0f, staminaCost = 0f, lunge = 0.3f, impact = 0f, hitboxMask = 0,
            raised = new KeyPose(0f, 178f, 70f, 0f, -22f, 10f),
            follow = new KeyPose(0f, 25f, 0f, 0f, 38f, 42f),
        };

        // ------------------------------------------------------------------ Knight of Overtime (body scale 1.25)
        // Every windup reaches a big, readable pose (sword far back / high) and holds it for a
        // moment (raiseTime < 1) before the swing, so the player can see it coming.
        // Hitboxes: 0 sword blade, 1 stamp shockwave (in front, on the ground), 2 overtime blast (around it).
        public const int KnightBlade = 0, KnightStamp = 1, KnightBlast = 2;
        public static readonly UnityEngine.Vector3 KnightStampCentre = new(0f, 0.3f, 1.3f);   // root space
        public const float KnightStampRadius = 2.7f;
        public const float KnightBlastRadius = 4.2f;

        static AttackData Extra(int n, float windup, float raise, float recovery, float cancel, float damage, float lunge, float impact,
                                KeyPose raised, KeyPose follow, Telegraph tg = default) => new()
        {
            name = $"Extra Work {n}",
            windup = windup, raiseTime = raise, active = 0.14f, recovery = recovery, cancelAfter = cancel,
            damage = damage, lunge = lunge, impact = impact, raised = raised, follow = follow, telegraph = tg,
        };

        // "one more thing before you go": forehand, backhand, overhead
        public static AttackData[] EnemyCombo() => new[]
        {
            Extra(1, 0.75f, 0.65f, 0.45f, 0.15f, 18f, 0.6f, 1f,
                  new KeyPose(105f, 62f, 35f, 55f, 0f, 5f), new KeyPose(-50f, 48f, 10f, -35f, 15f, 20f)),
            Extra(2, 0.6f, 0.65f, 0.45f, 0.15f, 18f, 0.6f, 1f,
                  new KeyPose(-75f, 58f, 25f, -55f, 0f, 10f), new KeyPose(80f, 50f, 10f, 35f, 15f, 22f)),
            Extra(3, 0.9f, 0.55f, 0.95f, 0.95f, 28f, 0.8f, 2f,
                  new KeyPose(10f, 175f, 35f, 0f, -18f, 5f), new KeyPose(0f, 40f, 0f, 0f, 25f, 25f), Telegraph.Box(3.2f, 1.2f, 0.3f)),
        };

        // overtime: the same three, then a fourth, a wide lunging forehand (cancels into nothing)
        public static AttackData[] EnemyComboOvertime()
        {
            var c = EnemyCombo();
            c[2].recovery = 0.45f;
            c[2].cancelAfter = 0.2f;
            return new[]
            {
                c[0], c[1], c[2],
                Extra(4, 0.7f, 0.6f, 1.0f, 1.0f, 24f, 1.4f, 1.8f,
                      new KeyPose(115f, 60f, 35f, 60f, 10f, 12f), new KeyPose(-60f, 46f, 10f, -45f, 20f, 30f), Telegraph.Box(4.0f, 3.6f, 0f)),
            };
        }

        // "right before clocking out": raised in 0.4 s, then held for 1.3 s before it falls: punishes rolling early
        public static AttackData EnemyDelayedSlam() => new()
        {
            name = "Last-Minute Slam",
            windup = 1.7f, raiseTime = 0.25f, active = 0.14f, recovery = 1.0f, cancelAfter = 1.0f,
            damage = 34f, lunge = 0.5f, impact = 2.5f,
            raised = new KeyPose(10f, 178f, 45f, 5f, -22f, 5f),
            follow = new KeyPose(0f, 38f, 0f, 0f, 28f, 28f),
            telegraph = Telegraph.Box(3.0f, 1.2f, 0.3f),
        };

        // finisher of the charge: long forward lunge with a forehand sweep
        public static AttackData EnemyLungeSlash() => new()
        {
            name = "Urgent Request",
            windup = 0.75f, raiseTime = 0.7f, active = 0.16f, recovery = 0.9f, cancelAfter = 0.9f,
            damage = 24f, lunge = 1.8f, impact = 1.5f,
            raised = new KeyPose(110f, 62f, 35f, 55f, 12f, 15f),
            follow = new KeyPose(-55f, 48f, 10f, -40f, 20f, 32f),
            telegraph = Telegraph.Box(4.2f, 3.6f, 0f),
        };

        // punish when the player swings next to it (still readable, just shorter)
        public static AttackData EnemyQuickJab() => new()
        {
            name = "Quick Reply",
            windup = 0.45f, raiseTime = 0.8f, active = 0.10f, recovery = 0.6f, cancelAfter = 0.6f,
            damage = 14f, lunge = 0.5f, impact = 0.8f,
            raised = new KeyPose(40f, 45f, 65f, 30f, 0f, 5f),
            follow = new KeyPose(-15f, 50f, 5f, -15f, 18f, 24f),
        };

        // Approval Stamp: crouches with the sword high, leaps onto the player and slams it down;
        // a circular shockwave where it lands and a red "approved" seal left on the ground.
        // The landing spot is aimed until the jump starts (drawn on the ground).
        public static AttackData EnemyApprovalStamp(bool quick = false) => new()
        {
            name = quick ? "Approval Stamp (again)" : "Approval Stamp",
            windup = quick ? 0.75f : 1.1f, raiseTime = 0.7f, active = 0.55f, recovery = quick ? 0.35f : 1.1f, cancelAfter = quick ? 0.3f : 1.1f,
            damage = 30f, lunge = 5f, lungeFrom = 1f, impact = 2.4f, leapHeight = 2.4f, liveFrom = 0.8f,
            hitboxMask = (1 << KnightBlade) | (1 << KnightStamp),
            telegraph = Telegraph.Circle(KnightStampRadius, KnightStampCentre.z, TelegraphAnchor.Landing),
            raised = new KeyPose(5f, 178f, 50f, 0f, 20f, 26f),     // crouched, sword high behind the head
            follow = new KeyPose(0f, 30f, 0f, 0f, 34f, 34f),       // slammed into the ground
        };

        // "Overtime!": at half HP it thrusts the sword up and a blast around it knocks the player
        // back; from then on it swings faster and stamps in barrages
        public static AttackData EnemyOvertime() => new()
        {
            name = "Overtime!",
            windup = 1.1f, raiseTime = 0.6f, active = 0.2f, recovery = 1.0f, cancelAfter = 1.0f,
            damage = 6f, lunge = 0f, impact = 1.8f,
            hitboxMask = 1 << KnightBlast,
            telegraph = Telegraph.Circle(KnightBlastRadius),
            raised = new KeyPose(0f, 150f, 60f, 0f, 18f, 18f),
            follow = new KeyPose(0f, 180f, 0f, 0f, -24f, 8f),
        };

        // ------------------------------------------------------------------ Knight: the overwork patterns
        // These fire things (AttackChain onActive -> KnightBrain); hitboxMask 0, the shots do the damage.

        // Memo Barrage, "one more small thing...": a backhand fling, a fan of memos flies out of the hand
        public static AttackData KnightMemoBarrage() => new()
        {
            name = "Memo Barrage",
            windup = 0.7f, raiseTime = 0.55f, trackUntil = 0.9f, active = 0.12f, recovery = 0.55f, cancelAfter = 0.5f,
            damage = 0f, lunge = 0.3f, impact = 0f, hitboxMask = 0,
            raised = new KeyPose(-80f, 72f, 45f, -55f, -4f, 8f),
            follow = new KeyPose(75f, 78f, 5f, 45f, 12f, 24f),
            telegraph = Telegraph.Cone(12f, 54f),
        };

        // Deadline Boomerang: cocks the sword far back and hurls it spinning; it comes back to the hand
        public static AttackData KnightDeadlineThrow() => new()
        {
            name = "Deadline Boomerang",
            windup = 0.95f, raiseTime = 0.6f, trackUntil = 0.85f, active = 0.1f, recovery = 0.45f, cancelAfter = 0.45f,
            damage = 0f, lunge = 0.4f, impact = 0f, hitboxMask = 0,
            raised = new KeyPose(115f, 95f, 50f, 65f, -6f, 8f),
            follow = new KeyPose(-35f, 75f, 0f, -35f, 18f, 28f),
        };

        // Workload: thrusts the sword at the sky and the work piles on: file boxes rain round the player
        public static AttackData KnightWorkload() => new()
        {
            name = "Workload",
            windup = 0.85f, raiseTime = 0.5f, active = 0.15f, recovery = 0.9f, cancelAfter = 0.9f,
            damage = 0f, lunge = 0f, impact = 0f, hitboxMask = 0,
            raised = new KeyPose(0f, 120f, 75f, 0f, 12f, 10f),
            follow = new KeyPose(0f, 178f, 0f, 0f, -20f, 6f),
        };

        // Rush Job: three dashing cuts straight through the player, each re-aimed (the lane is drawn)
        public static AttackData KnightRushJob(int n) => new()
        {
            name = $"Rush Job {n}",
            windup = n == 1 ? 0.75f : 0.5f, raiseTime = 0.6f, active = 0.2f,
            recovery = n == 3 ? 1.1f : 0.22f, cancelAfter = n == 3 ? 1.1f : 0.18f,
            damage = 20f, lunge = 6f, lungeFrom = 0.92f, impact = 1.4f,
            raised = n == 2 ? new KeyPose(-75f, 58f, 25f, -55f, 8f, 18f) : new KeyPose(110f, 62f, 35f, 55f, 12f, 18f),
            follow = n == 2 ? new KeyPose(80f, 50f, 10f, 35f, 20f, 34f) : new KeyPose(-55f, 48f, 10f, -40f, 20f, 34f),
        };

        // ------------------------------------------------------------------ training dummy
        public static AttackData OverheadSlam() => new()
        {
            name = "Overhead Slam",
            windup = 0.70f, active = 0.14f, recovery = 0.70f, cancelAfter = 0.5f,
            damage = 25f, staminaCost = 0f, lunge = 0.3f, impact = 2f,
            raised = new KeyPose(10f, 165f, 30f, 0f, -10f, 5f),
            follow = new KeyPose(0f, 40f, 0f, 0f, 25f, 25f),
        };
    }
}

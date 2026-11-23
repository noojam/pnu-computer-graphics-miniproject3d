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

        // ------------------------------------------------------------------ Knight (body scale 1.25)
        // Every windup reaches a big, readable pose (sword far back / high) and holds it for a
        // moment (raiseTime < 1) before the swing, so the player can see it coming.
        public static AttackData[] EnemyCombo() => new[]
        {
            new AttackData
            {
                name = "Combo 1 (forehand)",
                windup = 0.75f, raiseTime = 0.65f, active = 0.14f, recovery = 0.45f, cancelAfter = 0.15f,
                damage = 18f, lunge = 0.6f, impact = 1f,
                raised = new KeyPose(105f, 62f, 35f, 55f, 0f, 5f),
                follow = new KeyPose(-50f, 48f, 10f, -35f, 15f, 20f),
            },
            new AttackData
            {
                name = "Combo 2 (backhand)",
                windup = 0.6f, raiseTime = 0.65f, active = 0.14f, recovery = 0.45f, cancelAfter = 0.15f,
                damage = 18f, lunge = 0.6f, impact = 1f,
                raised = new KeyPose(-75f, 58f, 25f, -55f, 0f, 10f),
                follow = new KeyPose(80f, 50f, 10f, 35f, 15f, 22f),
            },
            new AttackData
            {
                name = "Combo 3 (overhead)",
                windup = 0.9f, raiseTime = 0.55f, active = 0.14f, recovery = 0.95f, cancelAfter = 0.95f,
                damage = 28f, lunge = 0.8f, impact = 2f,
                raised = new KeyPose(10f, 175f, 35f, 0f, -18f, 5f),
                follow = new KeyPose(0f, 40f, 0f, 0f, 25f, 25f),
                telegraph = Telegraph.Box(3.2f, 1.2f, 0.3f),
            },
        };

        // raised in 0.4 s, then held for 1 s before it falls: punishes rolling early
        public static AttackData EnemyDelayedSlam() => new()
        {
            name = "Delayed slam",
            windup = 1.4f, raiseTime = 0.3f, active = 0.14f, recovery = 1.0f, cancelAfter = 1.0f,
            damage = 32f, lunge = 0.5f, impact = 2.5f,
            raised = new KeyPose(10f, 175f, 45f, 5f, -20f, 5f),
            follow = new KeyPose(0f, 38f, 0f, 0f, 28f, 28f),
            telegraph = Telegraph.Box(3.0f, 1.2f, 0.3f),
        };

        // finisher of the charge: long forward lunge with a forehand sweep
        public static AttackData EnemyLungeSlash() => new()
        {
            name = "Lunge slash",
            windup = 0.75f, raiseTime = 0.7f, active = 0.16f, recovery = 0.9f, cancelAfter = 0.9f,
            damage = 24f, lunge = 1.8f, impact = 1.5f,
            raised = new KeyPose(110f, 62f, 35f, 55f, 12f, 15f),
            follow = new KeyPose(-55f, 48f, 10f, -40f, 20f, 32f),
            telegraph = Telegraph.Box(4.2f, 3.6f, 0f),
        };

        // punish when the player swings next to it (still readable, just shorter)
        public static AttackData EnemyQuickJab() => new()
        {
            name = "Quick jab",
            windup = 0.45f, raiseTime = 0.8f, active = 0.10f, recovery = 0.6f, cancelAfter = 0.6f,
            damage = 14f, lunge = 0.5f, impact = 0.8f,
            raised = new KeyPose(40f, 45f, 65f, 30f, 0f, 5f),
            follow = new KeyPose(-15f, 50f, 5f, -15f, 18f, 24f),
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

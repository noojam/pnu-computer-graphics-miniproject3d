// Worrymaw's attacks (the worry monster). Every one has a long, exaggerated windup that reaches its
// raised pose and holds it (raiseTime < 1), its eyes flash as it starts, and the area it will hit
// is drawn on the ground while it winds up, so each can be read and dodged.
// Enraged only: Dread Pulse, Spiral Thought (double spin), a second Panic Rush, Racing Thoughts,
// the Dread Gaze sweeping back again.
// Flight (BeastBrain): takes off, circles the player shooting bolts from its eyes, dives: Crash Landing.
namespace Combat
{
    public static class BeastAttacks
    {
        static int M(params int[] b) => BeastBody.Mask(b);

        public static BeastAttackData SwipeR() => new()
        {
            name = "Nagging Claw R",
            windup = 0.95f, raiseTime = 0.6f, active = 0.2f, recovery = 0.55f, cancelAfter = 0.3f,
            damage = 22f, impact = 1.4f, lunge = 0.9f, hitboxMask = M(BeastBody.ClawR),
            telegraph = Telegraph.Cone(4.4f, 120f, 0.6f),
            beastRaised = new BeastPose { pawR = 95f, pawOutR = 55f, bodyRoll = -12f, bodyYaw = 15f, neckYaw = -20f, jaw = 20f, bodyLift = 0.15f },
            beastFollow = new BeastPose { pawR = 45f, pawOutR = -40f, bodyRoll = 6f, bodyYaw = -25f, neckYaw = 15f, jaw = 10f },
        };

        public static BeastAttackData SwipeL() => new()
        {
            name = "Nagging Claw L",
            windup = 0.8f, raiseTime = 0.6f, active = 0.2f, recovery = 0.6f, cancelAfter = 0.3f,
            damage = 22f, impact = 1.4f, lunge = 0.9f, hitboxMask = M(BeastBody.ClawL),
            telegraph = Telegraph.Cone(4.4f, 120f, 0.6f),
            beastRaised = new BeastPose { pawL = 95f, pawOutL = 55f, bodyRoll = 12f, bodyYaw = -15f, neckYaw = 20f, jaw = 20f, bodyLift = 0.15f },
            beastFollow = new BeastPose { pawL = 45f, pawOutL = -40f, bodyRoll = -6f, bodyYaw = 25f, neckYaw = -15f, jaw = 10f },
        };

        // enraged combo finisher: both paws high, slammed down with a shockwave
        public static BeastAttackData Crush() => new()
        {
            name = "Crushing Weight",
            windup = 1.0f, raiseTime = 0.6f, active = 0.12f, recovery = 0.9f, cancelAfter = 0.9f,
            damage = 30f, impact = 2.4f, lunge = 0.5f, hitboxMask = M(BeastBody.ClawL, BeastBody.ClawR, BeastBody.Shockwave), liveFrom = 0.4f,
            telegraph = Telegraph.Circle(BeastBody.ShockwaveRadius, BeastBody.ShockwaveCentre.z),
            beastRaised = new BeastPose { bodyPitch = 30f, pawL = 110f, pawR = 110f, neckPitch = 25f, jaw = 35f },
            beastFollow = new BeastPose { bodyPitch = -8f, pawL = 25f, pawR = 25f, neckPitch = -20f, jaw = 10f },
        };

        // rears up on its hind legs and pounds the ground in front
        public static BeastAttackData GroundPound() => new()
        {
            name = "Heavy Heart",
            windup = 1.35f, raiseTime = 0.55f, active = 0.14f, recovery = 1.1f, cancelAfter = 1.1f,
            damage = 34f, impact = 2.6f, lunge = 0.6f, hitboxMask = M(BeastBody.ClawL, BeastBody.ClawR, BeastBody.Shockwave), liveFrom = 0.4f,
            telegraph = Telegraph.Circle(BeastBody.ShockwaveRadius, BeastBody.ShockwaveCentre.z),
            beastRaised = new BeastPose { bodyPitch = 42f, pawL = 115f, pawR = 115f, pawOutL = 15f, pawOutR = 15f, neckPitch = 30f, jaw = 45f, tailLift = -25f },
            beastFollow = new BeastPose { bodyPitch = -8f, pawL = 20f, pawR = 20f, neckPitch = -20f, jaw = 15f, tailLift = 10f },
        };

        // head pulled back, jaws wide, then a lunging bite straight ahead
        public static BeastAttackData Bite() => new()
        {
            name = "Gnawing Bite",
            windup = 0.95f, raiseTime = 0.65f, active = 0.16f, recovery = 0.85f, cancelAfter = 0.85f,
            damage = 30f, impact = 1.8f, lunge = 2.6f, lungeFrom = 0.85f, hitboxMask = M(BeastBody.Jaw),
            telegraph = Telegraph.Box(5.8f, 1.8f, 0.8f),
            beastRaised = new BeastPose { neckPitch = 30f, jaw = 55f, bodyPitch = 10f, bodyLift = 0.1f, tailLift = 15f },
            beastFollow = new BeastPose { neckPitch = -22f, jaw = 4f, bodyPitch = -10f, bodyLift = -0.1f },
        };

        // coils to one side, then spins a full turn sweeping the tail around
        public static BeastAttackData TailSweep() => new()
        {
            name = "Tail of Doubt",
            windup = 1.05f, raiseTime = 0.65f, active = 0.5f, recovery = 0.8f, cancelAfter = 0.8f,
            damage = 26f, impact = 2.2f, lunge = 0f, hitboxMask = M(BeastBody.Tail1, BeastBody.Tail2, BeastBody.Tail3),
            telegraph = Telegraph.Circle(5.4f),
            beastRaised = new BeastPose { spin = -40f, tailYaw = -50f, bodyLift = -0.2f, neckYaw = -35f, tailLift = 10f },
            beastFollow = new BeastPose { spin = 360f, tailYaw = 30f, tailLift = 15f, bodyLift = -0.1f },
        };

        // crouches, then jumps onto the player (the landing spot is aimed until it jumps)
        public static BeastAttackData LeapSlam() => new()
        {
            name = "What-If Leap",
            windup = 1.15f, raiseTime = 0.8f, active = 0.6f, recovery = 1.1f, cancelAfter = 1.1f,
            damage = 36f, impact = 2.6f, lunge = 6f, lungeFrom = 1f, liveFrom = 0.78f, leapHeight = 2.6f,
            hitboxMask = M(BeastBody.Shockwave),
            telegraph = Telegraph.Circle(BeastBody.ShockwaveRadius, BeastBody.ShockwaveCentre.z, TelegraphAnchor.Landing),
            beastRaised = new BeastPose { bodyLift = -0.5f, bodyPitch = -6f, neckPitch = -12f, tailLift = 25f, jaw = 15f },
            beastFollow = new BeastPose { bodyLift = 0f, bodyPitch = -10f, pawL = 30f, pawR = 30f, jaw = 35f, neckPitch = -15f },
        };

        // lowers its horns, scrapes, then rushes in a straight line
        public static BeastAttackData Charge() => new()
        {
            name = "Panic Rush",
            windup = 1.3f, raiseTime = 0.7f, active = 1.1f, recovery = 1.0f, cancelAfter = 1.0f,
            damage = 30f, impact = 2.4f, lunge = 14f, lungeFrom = 1f, hitboxMask = M(BeastBody.BodyBox, BeastBody.Jaw),
            telegraph = Telegraph.Box(14.5f, 3.0f, 0f),
            beastRaised = new BeastPose { neckPitch = -30f, bodyLift = -0.3f, bodyPitch = -8f, pawR = 40f, jaw = 20f, tailLift = 20f },
            beastFollow = new BeastPose { neckPitch = -25f, bodyLift = -0.15f, bodyPitch = -6f, jaw = 25f, tailLift = 25f },
        };

        // rears its head and roars: a short-range blast that knocks the player back
        public static BeastAttackData Roar() => new()
        {
            name = "Scream",
            windup = 0.9f, raiseTime = 0.7f, active = 0.25f, recovery = 1.3f, cancelAfter = 1.3f,
            damage = 6f, impact = 1.6f, lunge = 0f, hitboxMask = M(BeastBody.Roar),
            telegraph = Telegraph.Circle(BeastBody.RoarRadius),
            beastRaised = new BeastPose { bodyPitch = 10f, neckPitch = 40f, jaw = 15f, tailLift = 30f },
            beastFollow = new BeastPose { bodyPitch = 6f, neckPitch = 35f, jaw = 65f, tailLift = 40f },
        };
    
        // ------------------------------------------------------------------ enraged only
        // rears up as high as it can, every eye wide open, holds it... then slams down: a shockwave
        // all around it. Run out of the circle or roll through the blast.
        public static BeastAttackData DreadPulse() => new()
        {
            name = "Dread Pulse",
            windup = 1.7f, raiseTime = 0.45f, active = 0.16f, recovery = 1.4f, cancelAfter = 1.4f,
            damage = 32f, impact = 2.6f, lunge = 0f, hitboxMask = M(BeastBody.Pulse), liveFrom = 0.35f,
            telegraph = Telegraph.Circle(BeastBody.PulseRadius),
            beastRaised = new BeastPose { bodyPitch = 50f, neckPitch = 45f, jaw = 60f, pawL = 120f, pawR = 120f, pawOutL = 25f, pawOutR = 25f, tailLift = 35f },
            beastFollow = new BeastPose { bodyPitch = -10f, neckPitch = -25f, jaw = 20f, pawL = 15f, pawR = 15f, bodyLift = -0.2f, tailLift = -10f },
        };

        // the thought that goes round and round: the tail sweep, but two full turns
        public static BeastAttackData SpiralThought()
        {
            var a = TailSweep();
            a.name = "Spiral Thought";
            a.windup = 0.9f;
            a.active = 0.85f;
            a.recovery = 1.0f;
            a.cancelAfter = 1.0f;
            a.beastFollow.spin = 720f;
            return a;
        }

        // ------------------------------------------------------------------ eyes, flight, racing thoughts
        // every eye fixes on the player, then a beam from its eyes sweeps across the ground ahead, from
        // its left to its right. The beam slants down: it passes over anyone close to the monster.
        public static BeastAttackData DreadGaze() => new()
        {
            name = "Dread Gaze",
            windup = 1.35f, raiseTime = 0.5f, active = 1.5f, recovery = 0.9f, cancelAfter = 0.9f,
            damage = 22f, impact = 1.5f, lunge = 0f, hitboxMask = M(BeastBody.Gaze),
            telegraph = Telegraph.Cone(13.5f, 125f),
            beastRaised = new BeastPose { bodyYaw = -62f, neckPitch = -6f, jaw = 30f, bodyLift = 0.15f, pawOutL = 12f, pawOutR = 12f, tailLift = 25f },
            beastFollow = new BeastPose { bodyYaw = 62f, neckPitch = -6f, jaw = 30f, bodyLift = 0.15f, pawOutL = 12f, pawOutR = 12f, tailLift = 25f },
        };

        // enraged: the beam sweeps straight back (chained to the first sweep at once)
        public static BeastAttackData DreadGazeBack()
        {
            var a = DreadGaze();
            a.name = "Dread Gaze (back)";
            a.windup = 0.3f;
            a.raiseTime = 1f;
            a.active = 1.3f;
            a.telegraph = default;
            (a.beastRaised, a.beastFollow) = (a.beastFollow, a.beastRaised);
            return a;
        }

        // the dive from the sky ends here: it hits the ground, a shockwave all around, and it lies
        // sprawled for a moment (the opening)
        public static BeastAttackData CrashLanding() => new()
        {
            name = "Crash Landing",
            windup = 0.04f, raiseTime = 1f, active = 0.16f, recovery = 1.7f, cancelAfter = 1.7f,
            damage = 32f, impact = 2.6f, lunge = 0f, hitboxMask = M(BeastBody.Crash),
            beastRaised = new BeastPose { bodyLift = 0.1f, pawL = 35f, pawR = 35f, jaw = 45f, neckPitch = -10f },
            beastFollow = new BeastPose { bodyLift = -0.5f, pawOutL = 40f, pawOutR = 40f, neckPitch = -32f, jaw = 25f, tailLift = -25f, bodyRoll = 6f },
        };

        // shudders, every eye bulging... and some of them come out and fly at you
        public static BeastAttackData PryingEyes() => new()
        {
            name = "Prying Eyes",
            windup = 0.95f, raiseTime = 0.6f, active = 0.35f, recovery = 0.8f, cancelAfter = 0.8f,
            damage = 0f, impact = 0f, lunge = 0f, hitboxMask = 0,
            beastRaised = new BeastPose { bodyPitch = 14f, neckPitch = 35f, jaw = 35f, tailLift = 30f, bodyLift = 0.2f },
            beastFollow = new BeastPose { bodyPitch = 4f, neckPitch = 22f, jaw = 50f, tailLift = 35f, bodyRoll = 4f },
        };

        // enraged: it turns on the spot, slowly, and thoughts race out of its back spikes in spirals
        public static BeastAttackData RacingThoughts() => new()
        {
            name = "Racing Thoughts",
            windup = 1.0f, raiseTime = 0.6f, active = 3.4f, recovery = 1.0f, cancelAfter = 1.0f,
            damage = 0f, impact = 0f, lunge = 0f, hitboxMask = 0,
            beastRaised = new BeastPose { bodyLift = -0.3f, neckPitch = 18f, jaw = 40f, tailLift = 35f, pawOutL = 20f, pawOutR = 20f },
            beastFollow = new BeastPose { spin = 360f, bodyLift = -0.3f, neckPitch = 18f, jaw = 40f, tailLift = 35f, pawOutL = 20f, pawOutR = 20f },
        };

        // after a rush it turns round and goes again at once: the same rush, a short windup
        public static BeastAttackData PanicRushAgain()
        {
            var a = Charge();
            a.name = "Panic Rush (again)";
            a.windup = 0.75f;
            a.raiseTime = 0.5f;
            return a;
        }
    }
}

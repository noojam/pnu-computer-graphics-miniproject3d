// The Deadline Clock's attacks. Its hands are its blades: they grow out of the face and swing.
// Hand angles are degrees clockwise from 12 as seen from the front. With the body turned side-on
// (yaw +90: the face looks right), 90 points straight ahead; with yaw -90 (face looks left), -90 does.
//
//   Tick / Tock        side-on vertical chops: the minute hand from the right, the hour hand from the left
//   Minute Sweep       one hand stuck out sideways, the whole clock spins: a ring all around it
//   Time's Up          rocks back, then falls flat on its face (lies there: the opening to punish)
//   Countdown          both hands to 12: countdown circles appear under the player and go off later
//   Alarm              the bells ring: rings of sound race out along the ground (jump or roll them)
//   Overdue!           (once, at half HP) a blast all around plus a burst of alarm rings
namespace Combat
{
    public static class ClockAttacks
    {
        static int M(params int[] bits)
        {
            int m = 0;
            foreach (int b in bits) m |= 1 << b;
            return m;
        }

        // side-on, the face (and the hands' pivot) would sit 0.54 m off to one side: the body shifts
        // the other way (pose.side) so the chop comes down on the line the clock faces
        const float FaceOffset = 0.54f;
        static Telegraph Chop() => Telegraph.Box(3.1f, 1.0f, 0.2f);

        public static ClockAttackData Tick() => new()
        {
            name = "Tick",
            windup = 0.9f, raiseTime = 0.6f, active = 0.18f, recovery = 0.55f, cancelAfter = 0.25f,
            damage = 24f, impact = 1.6f, lunge = 0.8f, hitboxMask = M(ClockBody.MinuteHand),
            telegraph = Chop(),
            clockRaised = new ClockPose { yaw = 90f, side = -FaceOffset, roll = -6f, lift = 0.15f, hands = 1f, minute = -45f, hour = 200f, minuteGrow = 1.6f },
            clockFollow = new ClockPose { yaw = 90f, side = -FaceOffset, roll = 4f, pitch = 6f, hands = 1f, minute = 135f, hour = 200f, minuteGrow = 1.6f },
        };

        public static ClockAttackData Tock() => new()
        {
            name = "Tock",
            windup = 0.75f, raiseTime = 0.7f, active = 0.2f, recovery = 0.75f, cancelAfter = 0.35f,
            damage = 28f, impact = 2.0f, lunge = 0.8f, hitboxMask = M(ClockBody.HourHand),
            telegraph = Chop(),
            clockRaised = new ClockPose { yaw = -90f, side = FaceOffset, roll = 6f, lift = 0.15f, hands = 1f, minute = 160f, hour = 45f, hourGrow = 2.6f },
            clockFollow = new ClockPose { yaw = -90f, side = FaceOffset, roll = -4f, pitch = 6f, hands = 1f, minute = 160f, hour = -135f, hourGrow = 2.6f },
        };

        // overdue: a third chop, the minute hand again, quicker
        public static ClockAttackData TickAgain()
        {
            var a = Tick();
            a.name = "Tick (again)";
            a.windup = 0.7f;
            a.raiseTime = 0.75f;
            a.recovery = 0.8f;
            a.cancelAfter = 0.8f;
            return a;
        }

        // the minute hand sticks out sideways and a little down, then the clock spins a full turn
        public static ClockAttackData MinuteSweep(bool overdue) => new()
        {
            name = overdue ? "Minute Sweep x2" : "Minute Sweep",
            windup = 1.2f, raiseTime = 0.55f, active = overdue ? 0.9f : 0.55f, recovery = 0.9f, cancelAfter = 0.9f,
            damage = 26f, impact = 2.0f, lunge = 0f, hitboxMask = M(ClockBody.MinuteHand, ClockBody.HourHand),
            telegraph = Telegraph.Circle(4.2f),
            clockRaised = new ClockPose { spin = -45f, lift = -0.1f, hands = 1f, minute = 105f, hour = 255f, minuteGrow = 2.6f, hourGrow = 1.0f },
            clockFollow = new ClockPose { spin = overdue ? 720f : 360f, lift = -0.05f, hands = 1f, minute = 105f, hour = 255f, minuteGrow = 2.6f, hourGrow = 1.0f },
        };

        // rocks back on its heels... and falls flat on its face. Then lies there for a while.
        public static ClockAttackData TimesUp() => new()
        {
            name = "Time's Up",
            windup = 1.3f, raiseTime = 0.6f, active = 0.24f, recovery = 2.0f, cancelAfter = 2.0f,
            damage = 34f, impact = 2.6f, lunge = 0.6f, lungeFrom = 0.9f, liveFrom = 0.55f,
            hitboxMask = M(ClockBody.BodySlam),
            telegraph = Telegraph.Box(4.4f, 3.0f, 0.4f),
            clockRaised = new ClockPose { pitch = -18f, lift = 0.1f, hands = 1f, minute = 0f, hour = 0f, bells = 0.2f },
            clockFollow = new ClockPose { pitch = 90f, hands = 1f, minute = 0f, hour = 0f },
            recoveryHold = 0.5f,
        };

        // both hands snap to 12 and the bells tremble: countdown circles appear under the player
        public static ClockAttackData Countdown() => new()
        {
            name = "Countdown",
            windup = 0.8f, raiseTime = 0.7f, active = 0.3f, recovery = 0.7f, cancelAfter = 0.7f,
            damage = 0f, impact = 0f, lunge = 0f, hitboxMask = 0,
            clockRaised = new ClockPose { pitch = -6f, lift = 0.25f, hands = 1f, minute = 0f, hour = 0f, minuteGrow = 0.3f, hourGrow = 0.3f, bells = 0.3f },
            clockFollow = new ClockPose { pitch = -4f, lift = 0.2f, hands = 1f, minute = 360f, hour = 0f, minuteGrow = 0.3f, hourGrow = 0.3f, bells = 0.4f },
        };

        // the hammer goes and the bells ring: alarm rings race out along the ground
        public static ClockAttackData Alarm() => new()
        {
            name = "Alarm",
            windup = 0.95f, raiseTime = 0.6f, active = 2.0f, recovery = 0.6f, cancelAfter = 0.6f,   // rings for the whole volley
            damage = 0f, impact = 0f, lunge = 0f, hitboxMask = 0,
            clockRaised = new ClockPose { pitch = -8f, lift = 0.1f, hands = 1f, minute = -30f, hour = 30f, bells = 0.35f },
            clockFollow = new ClockPose { pitch = -8f, lift = 0.15f, hands = 1f, minute = -30f, hour = 30f, bells = 1f },
        };

        // half dead and out of time: a blast all around it, every bell ringing at once
        public static ClockAttackData Overdue() => new()
        {
            name = "Overdue!",
            windup = 1.3f, raiseTime = 0.7f, active = 0.3f, recovery = 1.2f, cancelAfter = 1.2f,
            damage = 12f, impact = 2.6f, lunge = 0f, hitboxMask = M(ClockBody.Blast),
            telegraph = Telegraph.Circle(ClockBody.BlastRadius),
            clockRaised = new ClockPose { pitch = -14f, lift = 0.35f, hands = 1f, minute = 0f, hour = 0f, minuteGrow = 0.6f, hourGrow = 0.6f, bells = 0.6f },
            clockFollow = new ClockPose { pitch = 4f, lift = 0f, hands = 1f, minute = 720f, hour = 360f, minuteGrow = 0.6f, hourGrow = 0.6f, bells = 1f },
        };

        // after a time skip: appears behind the player and chops at once
        public static ClockAttackData SkipChop()
        {
            var a = Tick();
            a.name = "Out of Time";
            a.windup = 0.6f;
            a.raiseTime = 0.8f;
            return a;
        }
    }
}

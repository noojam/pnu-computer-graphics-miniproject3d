// Data for the Deadline Clock: its whole-body key pose and its attacks.
using System;
using UnityEngine;

namespace Combat
{
    /// <summary>A pose of the clock, interpolated field by field. Zero everywhere = standing, the hands
    /// telling the time (the waddle, ticking and flinches are added on top).</summary>
    [Serializable]
    public struct ClockPose
    {
        [Tooltip("+ = body turned to the right (90: the face looks to its right, its plane along the facing)")] public float yaw;
        [Tooltip("+ = tip forward onto the face (about the front of the feet), - = lean back")] public float pitch;
        [Tooltip("+ = lean onto the right side")] public float roll;
        [Tooltip("whole-body spin about the vertical axis (360 = a full turn)")] public float spin;
        [Tooltip("m, + = up")] public float lift;
        [Tooltip("m, + = shifted to the right (lines a side-on chop up with the facing)")] public float side;
        [Tooltip("0 = the hands tell the time, 1 = the hands take the angles below")] public float hands;
        [Tooltip("minute hand angle, clockwise from 12 as seen from the front (deg)")] public float minute;
        [Tooltip("hour hand angle, clockwise from 12 (deg)")] public float hour;
        [Tooltip("extra minute hand length (x its own length)")] public float minuteGrow;
        [Tooltip("extra hour hand length")] public float hourGrow;
        [Tooltip("0..1 the bells ringing (hammer + shaking)")] public float bells;

        public static ClockPose Lerp(in ClockPose a, in ClockPose b, float t)
        {
            float L(float x, float y) => x + (y - x) * t;
            return new ClockPose
            {
                yaw = L(a.yaw, b.yaw), pitch = L(a.pitch, b.pitch), roll = L(a.roll, b.roll), spin = L(a.spin, b.spin),
                lift = L(a.lift, b.lift), side = L(a.side, b.side), hands = L(a.hands, b.hands), minute = L(a.minute, b.minute), hour = L(a.hour, b.hour),
                minuteGrow = L(a.minuteGrow, b.minuteGrow), hourGrow = L(a.hourGrow, b.hourGrow), bells = L(a.bells, b.bells),
            };
        }
    }

    /// <summary>An attack of the clock: the shared timing/hit data plus its own key poses.</summary>
    [Serializable]
    public class ClockAttackData : AttackData
    {
        [Header("Pose (clock)")]
        public ClockPose clockRaised;
        public ClockPose clockFollow;
        [Tooltip("Fraction of the recovery spent still in the follow pose (lying on its face) before getting up")]
        [Range(0f, 0.95f)] public float recoveryHold;
    }
}

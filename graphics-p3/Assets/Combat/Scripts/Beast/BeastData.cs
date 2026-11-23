// Data for the four-legged monster: its key pose and its attacks.
using System;
using UnityEngine;

namespace Combat
{
    /// <summary>A whole-body pose of the beast, in degrees / metres, interpolated field by field.
    /// Zero everywhere = standing still (the walk cycle and head tracking are added on top).</summary>
    [Serializable]
    public struct BeastPose
    {
        [Tooltip("+ = rear up (front rises, rotating about the hind hips)")] public float bodyPitch;
        [Tooltip("+ = body turned to the right")] public float bodyYaw;
        [Tooltip("+ = lean onto the right side")] public float bodyRoll;
        [Tooltip("m, + = up (negative crouches)")] public float bodyLift;
        [Tooltip("+ = head up")] public float neckPitch;
        [Tooltip("+ = head to the right")] public float neckYaw;
        [Tooltip("jaw opening")] public float jaw;
        [Tooltip("front left / right leg swung forward (raise a paw)")] public float pawL, pawR;
        [Tooltip("front left / right leg swung out to the side")] public float pawOutL, pawOutR;
        [Tooltip("+ = whole tail to the right")] public float tailYaw;
        [Tooltip("+ = tail up")] public float tailLift;
        [Tooltip("whole-body spin about the vertical axis (360 = a full turn)")] public float spin;

        public static BeastPose Lerp(in BeastPose a, in BeastPose b, float t)
        {
            float L(float x, float y) => x + (y - x) * t;
            return new BeastPose
            {
                bodyPitch = L(a.bodyPitch, b.bodyPitch), bodyYaw = L(a.bodyYaw, b.bodyYaw), bodyRoll = L(a.bodyRoll, b.bodyRoll),
                bodyLift = L(a.bodyLift, b.bodyLift), neckPitch = L(a.neckPitch, b.neckPitch), neckYaw = L(a.neckYaw, b.neckYaw),
                jaw = L(a.jaw, b.jaw), pawL = L(a.pawL, b.pawL), pawR = L(a.pawR, b.pawR),
                pawOutL = L(a.pawOutL, b.pawOutL), pawOutR = L(a.pawOutR, b.pawOutR),
                tailYaw = L(a.tailYaw, b.tailYaw), tailLift = L(a.tailLift, b.tailLift), spin = L(a.spin, b.spin),
            };
        }
    }

    /// <summary>An attack of the beast: the shared timing/hit data plus its own key poses.</summary>
    [Serializable]
    public class BeastAttackData : AttackData
    {
        [Header("Pose (beast)")]
        public BeastPose beastRaised;
        public BeastPose beastFollow;
        [Tooltip("Height of the jump arc during the active phase (leaps)")]
        public float leapHeight;
    }
}

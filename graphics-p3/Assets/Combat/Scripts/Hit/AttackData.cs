// Data for one melee attack: phase timing, effect, and the two key poses the swing passes through.
//
//   |---- windup ----|-- active --|------ recovery ------|
//   stance -> raised   raised -> follow   follow -> stance
//                      (hitbox live)      (after cancelAfter: next attack / roll may start)
using System;
using UnityEngine;

namespace Combat
{
    /// <summary>A key pose of the attacking arm and body, in degrees (interpolated field by field).</summary>
    [Serializable]
    public struct KeyPose
    {
        [Tooltip("Right upper arm direction around the chest: 0 forward, +90 right, -90 left")]
        public float armYaw;
        [Tooltip("Right upper arm raise: 0 hanging, 90 horizontal, 180 straight up")]
        public float armRaise;
        [Tooltip("Right elbow bend")]
        public float elbow;
        [Tooltip("Chest twist, + = to the right (hips take 30 %, spine 70 %)")]
        public float torsoYaw;
        [Tooltip("Forward lean of the chest")]
        public float torsoLean;
        [Tooltip("Stance: left leg forward / right leg back")]
        public float stride;

        public KeyPose(float armYaw, float armRaise, float elbow, float torsoYaw, float torsoLean, float stride)
        {
            this.armYaw = armYaw; this.armRaise = armRaise; this.elbow = elbow;
            this.torsoYaw = torsoYaw; this.torsoLean = torsoLean; this.stride = stride;
        }

        public static KeyPose Lerp(KeyPose a, KeyPose b, float t) => new(
            Mathf.Lerp(a.armYaw, b.armYaw, t), Mathf.Lerp(a.armRaise, b.armRaise, t), Mathf.Lerp(a.elbow, b.elbow, t),
            Mathf.Lerp(a.torsoYaw, b.torsoYaw, t), Mathf.Lerp(a.torsoLean, b.torsoLean, t), Mathf.Lerp(a.stride, b.stride, t));
    }

    [Serializable]
    public class AttackData
    {
        public string name = "Attack";

        [Header("Timing (seconds)")]
        public float windup = 0.3f;
        public float active = 0.12f;
        public float recovery = 0.4f;
        [Tooltip("Seconds into recovery after which the next attack or a roll may start")]
        public float cancelAfter = 0.12f;
        [Tooltip("Fraction of the windup spent raising the weapon; the rest is held (a delayed attack)")]
        [Range(0.05f, 1f)] public float raiseTime = 1f;
        [Tooltip("Fraction of the windup an enemy keeps turning to the player; after that the attack is committed (side-step it)")]
        [Range(0f, 1f)] public float trackUntil = 1f;

        [Header("Effect")]
        public float damage = 20f;
        public float staminaCost = 15f;
        [Tooltip("Metres stepped forward, from lungeFrom x windup to the end of the active phase")]
        public float lunge = 0.4f;
        [Range(0f, 1f)] public float lungeFrom = 0.6f;
        [Tooltip("Height (m) of the jump arc during the active phase: a leap (the body only, the root stays down)")]
        public float leapHeight;
        [Tooltip("Poise damage / flinch strength / knockback")]
        public float impact = 1f;

        [Header("Hitboxes")]
        [Tooltip("Which of the attacker's hitboxes are live (bit i = hitbox i)")]
        public int hitboxMask = 1;
        [Tooltip("Fraction of the active phase before the hitboxes go live (a leap only hurts on landing)")]
        [Range(0f, 1f)] public float liveFrom = 0f;

        [Header("Warning shown on the ground while winding up")]
        public Telegraph telegraph;

        [Header("Pose (humanoid)")]
        public KeyPose raised;
        public KeyPose follow;

        public float Duration => windup + active + recovery;

        /// <summary>A copy that can be changed without touching this one.</summary>
        public AttackData Clone() => (AttackData)MemberwiseClone();
    }

    public enum TelegraphShape { None, Circle, Cone, Box }
    public enum TelegraphAnchor { Self, Landing }

    /// <summary>Danger area drawn on the ground during the windup, in the attacker's ground space.</summary>
    [Serializable]
    public struct Telegraph
    {
        public TelegraphShape shape;
        [Tooltip("Self: around the attacker (frozen when the attack fires). Landing: where a leap lands.")]
        public TelegraphAnchor anchor;
        [Tooltip("Circle centre / cone or box start, local to the anchor")]
        public Vector3 offset;
        [Tooltip("Circle radius, cone length or box length (m)")]
        public float size;
        [Tooltip("Cone angle (degrees) or box width (m)")]
        public float width;

        public static Telegraph Circle(float radius, float forward = 0f, TelegraphAnchor anchor = TelegraphAnchor.Self) =>
            new() { shape = TelegraphShape.Circle, size = radius, offset = new Vector3(0f, 0f, forward), anchor = anchor };
        public static Telegraph Cone(float length, float angle, float forward = 0f) =>
            new() { shape = TelegraphShape.Cone, size = length, width = angle, offset = new Vector3(0f, 0f, forward) };
        public static Telegraph Box(float length, float width, float forward = 0f) =>
            new() { shape = TelegraphShape.Box, size = length, width = width, offset = new Vector3(0f, 0f, forward) };
    }

    /// <summary>One landed (or dodged) contact.</summary>
    public struct HitInfo
    {
        public MeleeAttacker attacker;
        public float damage;
        public float impact;
        public Vector3 point;      // contact point on the hurt capsule
        public Vector3 direction;  // hitbox motion this frame (where the hit pushes)
        public Bone bone;          // body part that was hit (humanoids)
        public string partName;    // body part that was hit (any body)
    }
}

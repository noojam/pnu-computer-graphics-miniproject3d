// Worrymaw's wings: folded up against its back while it prowls, spread wide and beating while it
// flies (BeastAnimator.flight). Each wing is one joint on the torso; built pointing straight out
// sideways (that is the spread pose), folded = swung back along the body and up.
using UnityEngine;

namespace Combat
{
    public class BeastWings : MonoBehaviour
    {
        public Transform left, right;
        public float flapSpeed = 7f;      // rad/s, the same beat as the body's hover bob
        public float flapAngle = 34f;
        public float foldedScale = 0.42f;

        BeastAnimator anim;
        Quaternion restL, restR;
        float spread;

        void Start()
        {
            anim = GetComponent<BeastAnimator>();
            if (left) restL = left.localRotation;
            if (right) restR = right.localRotation;
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f || !left || !right) return;
            spread = Mathf.MoveTowards(spread, anim ? anim.flight : 0f, dt * 2.5f);
            float s = Mathf.SmoothStep(0f, 1f, spread);
            // a beat: fast down stroke, slower up stroke
            float beat = Mathf.Sin(Time.time * flapSpeed);
            float flap = flapAngle * (beat > 0f ? beat : 0.7f * beat) * s;

            // left wing points -x: yaw -70 swings the tip back, roll -55 lifts it; right is mirrored
            Quaternion foldL = Quaternion.Euler(0f, -70f, 0f) * Quaternion.Euler(0f, 0f, -55f);
            Quaternion openL = Quaternion.Euler(0f, -12f, 0f) * Quaternion.Euler(0f, 0f, -flap);
            Quaternion foldR = Quaternion.Euler(0f, 70f, 0f) * Quaternion.Euler(0f, 0f, 55f);
            Quaternion openR = Quaternion.Euler(0f, 12f, 0f) * Quaternion.Euler(0f, 0f, flap);
            float size = Mathf.Lerp(foldedScale, 1f, s);
            left.localRotation = restL * Quaternion.Slerp(foldL, openL, s);
            right.localRotation = restR * Quaternion.Slerp(foldR, openR, s);
            left.localScale = right.localScale = Vector3.one * size;
        }
    }
}

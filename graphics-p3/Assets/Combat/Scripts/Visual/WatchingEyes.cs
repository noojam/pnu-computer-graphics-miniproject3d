// Many eyes over a body that blink on their own and turn to watch the player.
//
//   gaze    each eye turns from its rest direction towards the player's head, limited to a cone
//           (maxTurn) so it never looks into its own body, smoothed
//   blink   each eye has its own random timer; a blink squashes the eye along its local Y and back
//   wide    (set when enraged) no more blinking, every eye opens wider and tracks faster
//   dead    all eyes close
// Eyes are joints (local +Z = gaze) whose children are the eyeball parts.
using UnityEngine;

namespace Combat
{
    [DefaultExecutionOrder(80)]   // after the body has been posed this frame
    public class WatchingEyes : MonoBehaviour
    {
        public Transform[] eyes = System.Array.Empty<Transform>();
        public Vector2 blinkInterval = new(1.2f, 4.5f);
        public float blinkTime = 0.18f;
        public float maxTurn = 40f;
        public float trackSharpness = 6f;
        public float wideScale = 1.3f;
        [Tooltip("Panic: eyes wide open, no blinking")]
        public bool wide;

        Quaternion[] rest;
        Vector3[] restScale;
        float[] nextBlink, blinkAt;
        float wideK, shut;
        Transform target;
        Health health;

        void Start()
        {
            int n = eyes.Length;
            rest = new Quaternion[n];
            restScale = new Vector3[n];
            nextBlink = new float[n];
            blinkAt = new float[n];
            for (int i = 0; i < n; i++)
            {
                if (!eyes[i]) continue;
                rest[i] = eyes[i].localRotation;
                restScale[i] = eyes[i].localScale;
                nextBlink[i] = Time.time + Random.Range(0f, blinkInterval.y);
                blinkAt[i] = -99f;
            }
            var player = FindFirstObjectByType<PlayerController>();
            if (player) target = player.transform;
            health = GetComponent<Health>();
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f || rest == null) return;
            float now = Time.time;
            wideK = Mathf.MoveTowards(wideK, wide ? 1f : 0f, dt * 2f);
            shut = Mathf.MoveTowards(shut, health && health.IsDead ? 1f : 0f, dt * 1.5f);
            Vector3 look = target ? target.position + Vector3.up * 1.4f : transform.position + transform.forward * 10f;
            float cone = maxTurn * (1f + 0.5f * wideK) * Mathf.Deg2Rad;
            float k = 1f - Mathf.Exp(-trackSharpness * (1f + wideK) * dt);

            for (int i = 0; i < eyes.Length; i++)
            {
                var e = eyes[i];
                if (!e) continue;

                // gaze, in the parent's space
                Vector3 restFwd = rest[i] * Vector3.forward;
                Vector3 to = e.parent.InverseTransformDirection(look - e.position);
                if (to.sqrMagnitude > 1e-6f)
                {
                    Vector3 dir = Vector3.RotateTowards(restFwd, to.normalized, cone, 0f);
                    e.localRotation = Quaternion.Slerp(e.localRotation, Quaternion.FromToRotation(restFwd, dir) * rest[i], k);
                }

                // blink
                if (!wide && now >= nextBlink[i])
                {
                    blinkAt[i] = now;
                    nextBlink[i] = now + Random.Range(blinkInterval.x, blinkInterval.y);
                }
                float bt = (now - blinkAt[i]) / blinkTime;
                float lid = bt >= 0f && bt < 1f ? Mathf.Sin(Mathf.PI * bt) : 0f;   // 0 open .. 1 shut
                float open = Mathf.Lerp(1f, 0.08f, Mathf.Max(lid, shut));
                float big = Mathf.Lerp(1f, wideScale, wideK);
                Vector3 s = restScale[i];
                e.localScale = new Vector3(s.x * big, s.y * big * open, s.z * big);
            }
        }
    }
}

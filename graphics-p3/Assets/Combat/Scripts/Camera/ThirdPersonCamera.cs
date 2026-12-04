// Third-person orbit camera.
//   free:    mouse turns yaw/pitch around a pivot at the player's shoulders
//   locked:  yaw turns to look from the player at the target, pitch keeps the target in frame
//   always:  a sphere cast pulls the camera in front of walls/pillars (snap in, ease back out)
// Runs after the player moved this frame (execution order 100).
using UnityEngine;

namespace Combat
{
    [DefaultExecutionOrder(100)]
    public class ThirdPersonCamera : MonoBehaviour
    {
        public Transform target;
        public LockOnSystem lockOn;

        [Header("Orbit")]
        public float pivotHeight = 1.55f;
        public float distance = 4.5f;
        public float minPitch = -30f, maxPitch = 65f;
        public float sensitivity = 0.12f;        // degrees per mouse pixel
        public float followSharpness = 18f;

        [Header("Lock-on")]
        public float lockSharpness = 7f;
        public float lockPitch = 14f;            // look this much down at a target level with the player

        [Header("Collision")]
        public float collisionRadius = 0.25f;
        public float minDistance = 0.6f;

        [Header("Shake (trauma model: offset = trauma^2 x noise)")]
        public float shakeAngle = 3f;            // degrees at full trauma
        public float shakeOffset = 0.25f;        // metres at full trauma
        public float shakeDecay = 1.8f;          // trauma lost per real second

        [Header("Cinematic framing (skills)")]
        [Range(0f, 1f)] public float cinematic;  // 0 = normal; 1 = low, pulled back, looking up at the sky
        public float cinematicPitch = -7f;
        public float cinematicDistance = 2.5f;

        public static ThirdPersonCamera Instance { get; private set; }
        public float Yaw => yaw;
        public float Pitch => pitch;

        float yaw, pitch = 12f, dist, bonus, trauma;
        Vector3 pivot;
        bool recentering;
        float recenterYaw;

        void Awake() => Instance = this;

        /// <summary>Add camera shake (0..1; it adds up and decays on its own).</summary>
        public void Shake(float amount) => trauma = Mathf.Clamp01(trauma + amount);

        void Start() => Snap();

        /// <summary>Jump straight behind the target (after a teleport), no smoothing.</summary>
        public void Snap()
        {
            if (!target) return;
            recentering = false;
            pitch = 12f;
            yaw = target.eulerAngles.y;
            pivot = target.position + Vector3.up * pivotHeight;
            dist = distance;
            Place();
        }

        /// <summary>Swing smoothly behind the player (lock-on pressed with nothing to lock).</summary>
        public void Recenter(float yawDeg)
        {
            recentering = true;
            recenterYaw = yawDeg;
        }

        void LateUpdate()
        {
            if (!target) return;
            float dt = Time.deltaTime;
            pivot = Vector3.Lerp(pivot, target.position + Vector3.up * pivotHeight, 1f - Mathf.Exp(-followSharpness * dt));

            if (lockOn && lockOn.IsLocked)
            {
                recentering = false;
                Vector3 to = lockOn.Current.Position - pivot;
                Vector3 flat = new Vector3(to.x, 0f, to.z);
                if (flat.sqrMagnitude > 0.01f)
                {
                    float wantYaw = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
                    float wantPitch = Mathf.Clamp(lockPitch - Mathf.Atan2(to.y, flat.magnitude) * Mathf.Rad2Deg, -20f, 50f);
                    float k = 1f - Mathf.Exp(-lockSharpness * dt);
                    yaw = Mathf.LerpAngle(yaw, wantYaw, k);
                    pitch = Mathf.Lerp(pitch, wantPitch, k);
                }
            }
            else
            {
                Vector2 d = CombatInput.LookDelta;
                if (d.sqrMagnitude > 0f) recentering = false;
                yaw += d.x * sensitivity;
                pitch = Mathf.Clamp(pitch - d.y * sensitivity, minPitch, maxPitch);

                if (recentering)
                {
                    float k = 1f - Mathf.Exp(-10f * dt);
                    yaw = Mathf.LerpAngle(yaw, recenterYaw, k);
                    pitch = Mathf.Lerp(pitch, 12f, k);
                    if (Mathf.Abs(Mathf.DeltaAngle(yaw, recenterYaw)) < 0.5f) recentering = false;
                }
            }

            Place();
        }

        void Place()
        {
            var rot = Quaternion.Euler(Mathf.Lerp(pitch, cinematicPitch, cinematic), yaw, 0f);
            Vector3 back = rot * Vector3.back;
            // big targets pull the camera back a little so they fit in the frame
            float wantBonus = lockOn && lockOn.IsLocked ? lockOn.Current.cameraDistanceBonus : 0f;
            bonus = Mathf.Lerp(bonus, wantBonus, 1f - Mathf.Exp(-3f * Time.deltaTime));
            float full = distance + bonus + cinematicDistance * cinematic;
            float want = full;
            if (Physics.SphereCast(pivot, collisionRadius, back, out var hit, full, Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                want = Mathf.Max(minDistance, hit.distance);
            // pull in at once so walls never block the view, ease back out
            dist = want < dist ? want : Mathf.Lerp(dist, want, 1f - Mathf.Exp(-4f * Time.deltaTime));

            // shake on top, driven by real time so it keeps going through hit-stop freezes
            trauma = Mathf.Max(0f, trauma - shakeDecay * Time.unscaledDeltaTime);
            float s = trauma * trauma, t = Time.unscaledTime * 22f;
            float N(float seed) => Mathf.PerlinNoise(t, seed) * 2f - 1f;
            var shakeRot = Quaternion.Euler(N(1.3f) * shakeAngle * s, N(7.1f) * shakeAngle * s, N(13.7f) * shakeAngle * 0.6f * s);
            Vector3 shakePos = rot * new Vector3(N(21.3f), N(33.9f), 0f) * (shakeOffset * s);
            transform.SetPositionAndRotation(pivot + back * dist + shakePos, rot * shakeRot);
        }
    }
}

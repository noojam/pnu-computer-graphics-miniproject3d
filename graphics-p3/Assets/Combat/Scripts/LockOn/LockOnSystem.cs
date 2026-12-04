// Lock-on: pick a target, keep it while it stays valid, switch left/right with a mouse flick.
//
// Acquire  - among targets within range, inside a cone around the camera's view direction and in
//            line of sight, take the lowest score = angle off the view (weighted) + distance.
//            Nothing to lock: swing the camera behind the player instead.
// Keep     - drop the lock when the target is too far or out of sight for a while; when it is gone
//            (destroyed, killed) the lock moves straight on to the next target, if there is one.
// Switch   - signed horizontal angle of every target seen from the camera; take the nearest one
//            on the flicked side of the current target.
using UnityEngine;

namespace Combat
{
    public class LockOnSystem : MonoBehaviour
    {
        public ThirdPersonCamera cam;

        [Header("Acquire / keep")]
        public float acquireRange = 15f;
        public float keepRange = 20f;
        public float acquireAngle = 75f;       // half-cone around the camera forward, degrees
        public float loseSightTime = 1.0f;     // seconds a blocked target is kept
        public float eyeHeight = 1.5f;

        [Header("Switch")]
        public float flickPixels = 70f;        // sideways mouse movement that counts as a flick
        public float switchCooldown = 0.3f;

        public LockOnTarget Current { get; private set; }
        public bool IsLocked => Current != null;
        public event System.Action<LockOnTarget> Changed;

        float blockedFor, flick, cooldown;
        LockOnTarget self;

        Vector3 Eye => transform.position + Vector3.up * eyeHeight;

        void Awake() => self = GetComponent<LockOnTarget>();

        void Update()
        {
            float dt = Time.deltaTime;
            if (CombatInput.LockOnPressed)
            {
                if (IsLocked) Release();
                else if (!Acquire() && cam) cam.Recenter(transform.eulerAngles.y);
            }
            if (!IsLocked)
            {
                // the target was destroyed (Unity's null): on to the next one
                if (!ReferenceEquals(Current, null)) { Release(); Acquire(true); }
                return;
            }

            // still valid?
            if (!Current || !Current.CanBeTargeted) { Release(); Acquire(true); return; }   // e.g. a popped eye: on to the next
            if (FlatDistance(Current) > keepRange) { Release(); return; }
            if (Visible(Current)) blockedFor = 0f;
            else if ((blockedFor += dt) > loseSightTime) { Release(); return; }

            // flick to switch
            cooldown -= dt;
            flick = flick * Mathf.Exp(-10f * dt) + CombatInput.LookDelta.x;
            if (cooldown <= 0f && Mathf.Abs(flick) > flickPixels)
            {
                Switch(flick > 0f ? 1 : -1);
                flick = 0f;
                cooldown = switchCooldown;
            }
        }

        /// <param name="anyDirection">also behind the camera (moving on from a target that is gone)</param>
        public bool Acquire(bool anyDirection = false)
        {
            Vector3 view = ViewForward();
            LockOnTarget best = null;
            float bestScore = float.MaxValue;
            foreach (var t in LockOnTarget.All)
            {
                if (!Candidate(t, acquireRange)) continue;
                float angle = Vector3.Angle(view, Flat(t.Position - transform.position));
                if (angle > acquireAngle && !anyDirection) continue;
                float score = angle / acquireAngle + 0.5f * FlatDistance(t) / acquireRange;
                if (score < bestScore) { bestScore = score; best = t; }
            }
            if (best) Set(best);
            return best;
        }

        /// <param name="dir">+1 = next target to the right on screen, -1 = to the left</param>
        public void Switch(int dir)
        {
            if (!IsLocked) return;
            Vector3 view = ViewForward();
            Vector3 from = cam ? cam.transform.position : transform.position;
            float current = Vector3.SignedAngle(view, Flat(Current.Position - from), Vector3.up);

            LockOnTarget best = null;
            float bestDelta = float.MaxValue;
            foreach (var t in LockOnTarget.All)
            {
                if (t == Current || !Candidate(t, acquireRange)) continue;
                float a = Vector3.SignedAngle(view, Flat(t.Position - from), Vector3.up);
                float delta = (a - current) * dir;   // how far on the wanted side
                if (delta > 1f && delta < bestDelta) { bestDelta = delta; best = t; }
            }
            if (best) Set(best);
        }

        public void Release()
        {
            if (ReferenceEquals(Current, null)) return;
            Current = null;
            blockedFor = 0f;
            Changed?.Invoke(null);
        }

        void Set(LockOnTarget t)
        {
            Current = t;
            blockedFor = 0f;
            flick = 0f;
            Changed?.Invoke(t);
        }

        bool Candidate(LockOnTarget t, float range) =>
            t && t != self && t.CanBeTargeted && FlatDistance(t) <= range && Visible(t);

        bool Visible(LockOnTarget t) =>
            !Physics.Linecast(Eye, t.Position, Layers.EnvironmentMask, QueryTriggerInteraction.Ignore);

        float FlatDistance(LockOnTarget t) => Flat(t.Position - transform.position).magnitude;

        Vector3 ViewForward()
        {
            Vector3 f = Flat(cam ? cam.transform.forward : transform.forward);
            return f.sqrMagnitude > 1e-6f ? f.normalized : Vector3.forward;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
    }
}

// Hit-stop: when a blow lands, time nearly stops for a few hundredths of a second so the impact
// reads. Heavier hits freeze longer. Works on Time.timeScale, counted in real (unscaled) time.
using UnityEngine;

namespace Combat
{
    public class HitStop : MonoBehaviour
    {
        public float baseSeconds = 0.05f;
        public float secondsPerImpact = 0.025f;   // light (1) ~ 0.075 s, heavy (2.6) ~ 0.115 s
        [Range(0.001f, 1f)] public float frozenTimeScale = 0.03f;   // not 0: input and timers keep a pulse

        static HitStop instance;
        static float until;

        void Awake() => instance = this;

        void OnDisable()
        {
            Time.timeScale = 1f;
            if (instance == this) instance = null;
        }

        /// <summary>Called when a hit lands.</summary>
        public static void OnHit(float impact)
        {
            if (!instance || !instance.isActiveAndEnabled) return;
            float t = instance.baseSeconds + instance.secondsPerImpact * impact;
            until = Mathf.Max(until, Time.unscaledTime + t);
            Time.timeScale = instance.frozenTimeScale;   // takes effect from the next frame
        }

        /// <summary>Freeze time for a set number of real seconds (skill cinematics).</summary>
        public static void Freeze(float seconds)
        {
            if (!instance || !instance.isActiveAndEnabled) return;
            until = Mathf.Max(until, Time.unscaledTime + seconds);
            Time.timeScale = instance.frozenTimeScale;
        }

        public static bool Frozen => Time.unscaledTime < until;

        void Update()
        {
            Time.timeScale = Time.unscaledTime < until ? frozenTimeScale : 1f;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnPlay() => until = 0f;
    }
}

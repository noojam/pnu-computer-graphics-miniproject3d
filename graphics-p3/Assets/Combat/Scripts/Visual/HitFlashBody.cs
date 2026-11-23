// The whole body flashes white for a moment when it is hit (timed in real time, so the flash is
// visible through the hit-stop freeze).
using UnityEngine;

namespace Combat
{
    [RequireComponent(typeof(Health))]
    public class HitFlashBody : MonoBehaviour
    {
        [ColorUsage(false, true)] public Color flashColor = new(2.2f, 2.2f, 2.2f, 1f);
        public float duration = 0.09f;

        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        Renderer[] renderers;
        MaterialPropertyBlock mpb;
        float until = -1f;
        bool lit;

        void Awake()
        {
            renderers = GetComponentsInChildren<MeshRenderer>();
            mpb = new MaterialPropertyBlock();
            GetComponent<Health>().Hit += _ => until = Time.unscaledTime + duration;
        }

        void LateUpdate()
        {
            bool on = Time.unscaledTime < until;
            if (on == lit) return;
            lit = on;
            mpb.Clear();
            if (on) mpb.SetColor(BaseColor, flashColor);
            foreach (var r in renderers)
                if (r) r.SetPropertyBlock(on ? mpb : null);
        }
    }
}

// A bright flash on the eyes / visor the moment an attack starts winding up: the cue to watch.
using UnityEngine;

namespace Combat
{
    public class WindupFlash : MonoBehaviour
    {
        public Renderer[] glow = new Renderer[0];
        public Color flashColor = new(1f, 0.95f, 0.65f);
        public float duration = 0.45f;
        public float grow = 1.8f;   // scale at the peak of the flash

        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        MeleeAttacker attacker;
        Color[] baseColors;
        Vector3[] baseScales;
        MaterialPropertyBlock mpb;
        int seen = -1;
        float t = 99f;

        void Start()
        {
            attacker = GetComponent<MeleeAttacker>();
            mpb = new MaterialPropertyBlock();
            baseColors = new Color[glow.Length];
            baseScales = new Vector3[glow.Length];
            for (int i = 0; i < glow.Length; i++)
            {
                var m = glow[i] ? glow[i].sharedMaterial : null;
                baseColors[i] = m && m.HasProperty(BaseColor) ? m.GetColor(BaseColor) : Color.white;
                baseScales[i] = glow[i] ? glow[i].transform.localScale : Vector3.one;
            }
        }

        void LateUpdate()
        {
            if (!attacker) return;
            if (attacker.Busy && attacker.CurrentPhase == MeleeAttacker.Phase.Windup && attacker.AttackId != seen)
            {
                seen = attacker.AttackId;
                t = 0f;
            }
            t += Time.deltaTime;
            float k = t < duration ? Mathf.Sin(Mathf.PI * t / duration) : 0f;   // up and back down
            for (int i = 0; i < glow.Length; i++)
            {
                if (!glow[i]) continue;
                mpb.SetColor(BaseColor, Color.Lerp(baseColors[i], flashColor, k));
                glow[i].SetPropertyBlock(mpb);
                glow[i].transform.localScale = baseScales[i] * Mathf.Lerp(1f, grow, k);
            }
        }
    }
}

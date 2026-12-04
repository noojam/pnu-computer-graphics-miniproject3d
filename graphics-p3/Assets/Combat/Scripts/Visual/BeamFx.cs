// Draws a beam along one of the attacker's hitboxes (Worrymaw's Dread Gaze): a thin flickering aim
// line while the attack winds up, a thick glowing beam while it is live, sparks where it meets the
// ground. The beam is a stretched cylinder placed between the hitbox's two ends every frame.
using UnityEngine;

namespace Combat
{
    [RequireComponent(typeof(MeleeAttacker))]
    public class BeamFx : MonoBehaviour
    {
        public int hitbox;
        public Transform beam;        // a unit cylinder (height 2 along local Y), no collider
        public float aimWidth = 0.06f;
        [ColorUsage(false, true)] public Color sparkColor = new(2.2f, 1.6f, 0.4f);

        MeleeAttacker attacker;
        Renderer beamRenderer;
        float nextSpark;

        void Start()
        {
            attacker = GetComponent<MeleeAttacker>();
            if (beam) beamRenderer = beam.GetComponent<Renderer>();
            Show(false);
        }

        void Show(bool on)
        {
            if (beamRenderer && beamRenderer.enabled != on) beamRenderer.enabled = on;
        }

        void LateUpdate()
        {
            if (!beam || !attacker || hitbox >= attacker.hitboxes.Length || !attacker.Uses(hitbox) || !attacker.Busy)
            {
                Show(false);
                return;
            }
            var phase = attacker.CurrentPhase;
            if (phase == MeleeAttacker.Phase.Recovery && attacker.PhaseTime > 0.12f) { Show(false); return; }

            attacker.HitboxWorld(hitbox, out var a, out var b, out float r);
            Vector3 d = b - a;
            float len = d.magnitude;
            if (len < 0.01f) { Show(false); return; }
            float width = phase == MeleeAttacker.Phase.Windup
                ? aimWidth * (0.6f + 0.4f * Mathf.Sin(Time.time * 40f)) * Mathf.Clamp01(attacker.PhaseProgress * 2f)
                : 2f * r * (0.85f + 0.15f * Mathf.Sin(Time.time * 55f)) * (phase == MeleeAttacker.Phase.Recovery ? 0.4f : 1f);
            Show(true);
            beam.SetPositionAndRotation((a + b) * 0.5f, Quaternion.FromToRotation(Vector3.up, d / len));
            Vector3 ps = beam.parent ? beam.parent.lossyScale : Vector3.one;   // the body grows when enraged
            beam.localScale = new Vector3(width / ps.x, len * 0.5f / ps.y, width / ps.z);

            if (phase == MeleeAttacker.Phase.Active && CombatFx.I && Time.time >= nextSpark)
            {
                nextSpark = Time.time + 0.05f;
                Vector3 ground = new(b.x, transform.position.y + 0.05f, b.z);
                CombatFx.I.Sparks(ground, Vector3.up, 4, sparkColor, 5f);
                CombatFx.I.Dust(ground, 1, 0.8f);
            }
        }
    }
}

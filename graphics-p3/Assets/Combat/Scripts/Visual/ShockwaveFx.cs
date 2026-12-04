// Ground shockwave effects for slam attacks. The moment one of the listed hitboxes goes live:
//   ring    a flat additive ring that races out to the hitbox's radius and fades (blooms)
//   dust    a burst of dust and embers, camera shake by distance, a boom
//   seal    optionally a mark left on the ground (the Knight's approval stamp: a red double ring
//           with a check mark) that fades out after a few seconds
// Both textures are drawn procedurally from distances: to a circle (rings) and to line segments
// (the check), with a little noise in the seal's alpha so it reads as ink.
using System.Collections.Generic;
using UnityEngine;

namespace Combat
{
    [DefaultExecutionOrder(60)]   // after MeleeAttacker has run the hit test this frame
    public class ShockwaveFx : MonoBehaviour
    {
        [Tooltip("Indices of the attacker's ground hitboxes that make a shockwave")]
        public int[] hitboxes = { 1 };
        [ColorUsage(true, true)] public Color ringColor = new(2.2f, 1.6f, 0.9f, 1f);
        [Tooltip("Hitbox that also leaves a seal on the ground (-1 = none)")]
        public int sealHitbox = -1;
        public Color sealColor = new(0.85f, 0.04f, 0.05f, 0.92f);
        [Tooltip("Seal radius as a fraction of the shockwave radius")]
        public float sealSize = 0.62f;
        public float sealLife = 6f;
        public float shake = 0.4f;

        struct Decal { public Transform t; public Material m; public float born, life, r0, r1; public Color c; public bool ring; }

        static Texture2D ringTex, sealTex;
        readonly List<Decal> decals = new();
        MeleeAttacker attacker;
        int seen = -1;

        void Start() => attacker = GetComponent<MeleeAttacker>();

        void OnDestroy()
        {
            foreach (var d in decals) if (d.t) Destroy(d.t.gameObject);
        }

        void LateUpdate()
        {
            Animate();
            if (!attacker || !attacker.Busy || attacker.AttackId == seen) return;
            var a = attacker.Current;
            if (attacker.CurrentPhase != MeleeAttacker.Phase.Active || attacker.PhaseTime < a.active * a.liveFrom) return;
            foreach (int i in hitboxes)
            {
                if (i < 0 || i >= attacker.hitboxes.Length || !attacker.Uses(i)) continue;
                seen = attacker.AttackId;
                attacker.HitboxWorld(i, out var c, out _, out float r);
                Burst(new Vector3(c.x, transform.position.y, c.z), r, i == sealHitbox);
                break;
            }
        }

        /// <summary>Ring, dust, shake and boom at a point on the ground (also used for bombs).</summary>
        public void Burst(Vector3 at, float radius, bool seal)
        {
            var fx = CombatFx.I;
            if (!fx) return;
            Spawn(at + Vector3.up * 0.05f, fx.additive, Ring(), ringColor, radius * 0.25f, radius * 1.05f, 0.45f, true);
            if (seal)
                Spawn(at + Vector3.up * 0.03f, fx.alphaBlend, Seal(), sealColor, radius * sealSize * 1.25f, radius * sealSize, sealLife, false);
            fx.Dust(at, 10, 1.6f);
            fx.Embers(at + Vector3.up * 0.2f, 12, new Color(ringColor.r, ringColor.g, ringColor.b) * 0.5f, radius * 0.5f, 4f);
            var cam = ThirdPersonCamera.Instance;
            if (cam)
            {
                float d = Vector3.Distance(cam.transform.position, at);
                cam.Shake(shake * Mathf.Clamp01(1.4f - d / 25f));
            }
            fx.Play(ProceduralSfx.Boom, 0.55f, Random.Range(1.1f, 1.3f));
        }

        void Spawn(Vector3 at, Material baseMat, Texture2D tex, Color c, float r0, float r1, float life, bool ring)
        {
            if (!baseMat) return;
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = ring ? "Shockwave Ring" : "Seal";
            Destroy(go.GetComponent<Collider>());
            go.transform.SetPositionAndRotation(at, Quaternion.Euler(90f, transform.eulerAngles.y, 0f));   // flat, facing up
            var m = new Material(baseMat) { mainTexture = tex };
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = m;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            decals.Add(new Decal { t = go.transform, m = m, born = Time.time, life = life, r0 = r0, r1 = r1, c = c, ring = ring });
            Animate();
        }

        void Animate()
        {
            for (int i = decals.Count - 1; i >= 0; i--)
            {
                var d = decals[i];
                float u = (Time.time - d.born) / d.life;
                if (u >= 1f || !d.t)
                {
                    if (d.t) Destroy(d.t.gameObject);
                    Destroy(d.m);
                    decals.RemoveAt(i);
                    continue;
                }
                float r, a;
                if (d.ring) { r = Mathf.Lerp(d.r0, d.r1, 1f - (1f - u) * (1f - u)); a = 1f - u; }               // ease out, fade
                else { r = Mathf.Lerp(d.r0, d.r1, Mathf.SmoothStep(0f, 1f, u * 10f)); a = 1f - Mathf.SmoothStep(0.6f, 1f, u); }   // stamped down, lingers
                d.t.localScale = new Vector3(2f * r, 2f * r, 1f);
                Color c = d.c;
                c.a *= a;
                d.m.SetColor("_Tint", c);
            }
        }

        // ------------------------------------------------------------------ procedural textures
        // uv in [-1, 1]; alpha from distance fields
        static Texture2D Ring() => ringTex ??= Draw(128, (x, y) =>
        {
            float d = Mathf.Sqrt(x * x + y * y);
            return Mathf.SmoothStep(0.45f, 0.93f, d) * (1f - Mathf.SmoothStep(0.93f, 1f, d));   // bright rim, soft inside
        });

        static Texture2D Seal() => sealTex ??= Draw(256, (x, y) =>
        {
            float d = Mathf.Sqrt(x * x + y * y);
            float outer = Band(d, 0.84f, 0.96f);
            float inner = Band(d, 0.70f, 0.75f);
            var p = new Vector2(x, y);
            float check = Mathf.Min(Segment(p, new Vector2(-0.42f, 0.02f), new Vector2(-0.12f, -0.32f)),
                                    Segment(p, new Vector2(-0.12f, -0.32f), new Vector2(0.44f, 0.36f)));
            float stroke = 1f - Mathf.SmoothStep(0.075f, 0.1f, check);
            float ink = 0.72f + 0.28f * Mathf.PerlinNoise(x * 9f + 3f, y * 9f + 7f);   // uneven ink
            return Mathf.Max(Mathf.Max(outer, inner), stroke) * ink;
        });

        static float Band(float d, float lo, float hi) =>
            Mathf.SmoothStep(lo - 0.015f, lo + 0.015f, d) * (1f - Mathf.SmoothStep(hi - 0.015f, hi + 0.015f, d));

        static float Segment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return (p - (a + ab * t)).magnitude;
        }

        static Texture2D Draw(int n, System.Func<float, float, float> alpha)
        {
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    float x = (i + 0.5f) / n * 2f - 1f, y = (j + 0.5f) / n * 2f - 1f;
                    px[j * n + i] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(alpha(x, y)) * 255f));
                }
            tex.SetPixels32(px);
            tex.Apply(true);
            return tex;
        }
    }
}

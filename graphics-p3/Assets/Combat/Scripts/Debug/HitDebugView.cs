// Hit/hurt box debug view (toggle with H). Rebuilds one line mesh per frame and draws it with
// Graphics.RenderMesh, so it shows in the Game view, the Scene view and in builds.
//
//   hurt capsules   green;  cyan while invulnerable (roll i-frames);  red just after being hit
//   blade capsule   grey idle, yellow in windup, red while active (live)
//   swept trail     the blade positions of the active frames, fading out
//   markers         red cross = hit landed, cyan cross = dodged by i-frames
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Combat
{
    [DefaultExecutionOrder(90)]   // after the body is posed (0) and the hit tests ran (50)
    public class HitDebugView : MonoBehaviour
    {
        public Material lineMaterial;
        /// <summary>Shared debug switch (H): hit/hurt boxes here, enemy state labels in the HUD.</summary>
        public static bool Show = false;
        [Range(4, 32)] public int segments = 12;

        static readonly Color Hurt = new(0.3f, 1f, 0.4f, 0.9f);
        static readonly Color HurtInvuln = new(0.2f, 0.9f, 1f, 1f);
        static readonly Color HurtHit = new(1f, 0.2f, 0.2f, 1f);
        static readonly Color BladeIdle = new(0.7f, 0.7f, 0.7f, 0.6f);
        static readonly Color BladeWindup = new(1f, 0.85f, 0.2f, 1f);
        static readonly Color BladeActive = new(1f, 0.15f, 0.1f, 1f);
        static readonly Color Dodge = new(0.2f, 0.9f, 1f, 1f);

        Mesh mesh;
        readonly List<Vector3> verts = new();
        readonly List<Color> cols = new();
        readonly List<int> idx = new();

        void Update()
        {
            if (CombatInput.DebugTogglePressed) Show = !Show;
        }

        void LateUpdate()
        {
            if (!Show || !lineMaterial) return;
            verts.Clear(); cols.Clear(); idx.Clear();

            foreach (var body in Hurtboxes.All)
            {
                var hp = body.Health;
                if (hp && hp.IsDead) continue;
                Color c = Hurt;
                if (hp && hp.invulnerable != null && hp.invulnerable()) c = HurtInvuln;
                if (hp && Time.time - hp.LastHitTime < 0.25f) c = HurtHit;
                for (int i = 0; i < body.capsules.Length; i++)
                {
                    body.World(i, out var a, out var b, out float r);
                    Capsule(a, b, r, c);
                }
            }

            foreach (var atk in MeleeAttacker.All)
            {
                for (int h = 0; h < atk.hitboxes.Length; h++)
                {
                    if (!atk.hitboxes[h].bone) continue;
                    atk.HitboxWorld(h, out var a, out var b, out float r);
                    bool used = atk.Uses(h);
                    if (!used && r > 1.2f) continue;     // big area hitboxes (shockwave, roar) only when in use
                    Color c = !used ? BladeIdle : atk.CurrentPhase switch
                    {
                        MeleeAttacker.Phase.Windup => BladeWindup,
                        MeleeAttacker.Phase.Active => BladeActive,
                        _ => BladeIdle,
                    };
                    Capsule(a, b, r, c);

                    // swept area of the live frames: both end paths plus a rib per frame
                    var tr = atk.Trail(h);
                    for (int i = 0; i < tr.Count; i++)
                    {
                        float fade = 1f - Mathf.Clamp01((Time.time - tr[i].time) / 0.5f);
                        var tc = new Color(1f, 0.4f, 0.1f, 0.8f * fade);
                        Line(tr[i].a, tr[i].b, tc);
                        if (i > 0) { Line(tr[i - 1].a, tr[i].a, tc); Line(tr[i - 1].b, tr[i].b, tc); }
                    }
                }
            }

            foreach (var e in HitLog.Recent)
            {
                float age = Time.time - e.time;
                if (age > 0.8f) continue;
                var c = e.dodged ? Dodge : HurtHit;
                c.a = 1f - age / 0.8f;
                Cross(e.point, 0.15f, c);
            }

            if (mesh == null) mesh = new Mesh { name = "HitDebugLines", indexFormat = IndexFormat.UInt32 };
            mesh.Clear();
            mesh.SetVertices(verts);
            mesh.SetColors(cols);
            mesh.SetIndices(idx, MeshTopology.Lines, 0, false);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 10000f);
            var rp = new RenderParams(lineMaterial)
            {
                worldBounds = mesh.bounds,
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false,
            };
            Graphics.RenderMesh(rp, mesh, 0, Matrix4x4.identity);
        }

        void OnDestroy()
        {
            if (mesh) Destroy(mesh);
        }

        // ---------------------------------------------------------------- shapes
        void Line(Vector3 a, Vector3 b, Color c)
        {
            idx.Add(verts.Count); verts.Add(a); cols.Add(c);
            idx.Add(verts.Count); verts.Add(b); cols.Add(c);
        }

        void Cross(Vector3 p, float s, Color c)
        {
            Line(p - Vector3.right * s, p + Vector3.right * s, c);
            Line(p - Vector3.up * s, p + Vector3.up * s, c);
            Line(p - Vector3.forward * s, p + Vector3.forward * s, c);
        }

        // arc of a circle around `center` in the plane (u, v), from angle a0 to a1
        void Arc(Vector3 center, Vector3 u, Vector3 v, float r, float a0, float a1, int n, Color c)
        {
            Vector3 prev = center + (u * Mathf.Cos(a0) + v * Mathf.Sin(a0)) * r;
            for (int i = 1; i <= n; i++)
            {
                float a = Mathf.Lerp(a0, a1, i / (float)n);
                Vector3 p = center + (u * Mathf.Cos(a) + v * Mathf.Sin(a)) * r;
                Line(prev, p, c);
                prev = p;
            }
        }

        // wire capsule: a ring at each end, four side lines, two half-circle caps per end
        void Capsule(Vector3 a, Vector3 b, float r, Color c)
        {
            Vector3 axis = b - a;
            Vector3 dir = axis.sqrMagnitude > 1e-8f ? axis.normalized : Vector3.up;
            Vector3 u = Vector3.Cross(dir, Mathf.Abs(dir.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            Vector3 v = Vector3.Cross(dir, u);
            const float PI = Mathf.PI;
            int n = segments;

            if (axis.sqrMagnitude <= 1e-8f)   // sphere
            {
                Arc(a, u, v, r, 0f, 2f * PI, n, c);
                Arc(a, u, dir, r, 0f, 2f * PI, n, c);
                Arc(a, v, dir, r, 0f, 2f * PI, n, c);
                return;
            }
            Arc(a, u, v, r, 0f, 2f * PI, n, c);
            Arc(b, u, v, r, 0f, 2f * PI, n, c);
            Line(a + u * r, b + u * r, c);
            Line(a - u * r, b - u * r, c);
            Line(a + v * r, b + v * r, c);
            Line(a - v * r, b - v * r, c);
            Arc(b, u, dir, r, 0f, PI, n / 2, c);   // cap at b bulges along +dir
            Arc(b, v, dir, r, 0f, PI, n / 2, c);
            Arc(a, u, -dir, r, 0f, PI, n / 2, c);  // cap at a bulges along -dir
            Arc(a, v, -dir, r, 0f, PI, n / 2, c);
        }
    }
}

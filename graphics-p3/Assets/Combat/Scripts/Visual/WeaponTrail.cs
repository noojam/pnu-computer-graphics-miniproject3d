// Glowing ribbon behind a swinging blade.
// While the swing is live, the blade's two ends are recorded every frame; the ribbon between the
// recorded positions is rebuilt each frame with Catmull-Rom interpolation (a smooth arc even at
// low frame rates), fading out with age and towards the hilt. Drawn additively, so it blooms.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Combat
{
    [DefaultExecutionOrder(60)]   // after the body is posed
    public class WeaponTrail : MonoBehaviour
    {
        public MeleeAttacker attacker;
        public int hitbox = 0;
        public Material material;
        [ColorUsage(false, true)] public Color color = new(0.7f, 1.0f, 1.6f, 1f);
        public float lifetime = 0.12f;
        [Range(0f, 1f)] public float hiltFrac = 0.5f;   // ribbon starts this far up the blade
        [Range(1, 8)] public int subdivisions = 4;

        struct Sample { public Vector3 a, b; public float t; }
        readonly List<Sample> samples = new();
        readonly List<Vector3> verts = new();
        readonly List<Color> cols = new();
        readonly List<Vector2> uvs = new();
        readonly List<int> tris = new();
        Mesh mesh;
        Material mat;

        void Start()
        {
            if (material) mat = new Material(material);
            if (mat) mat.SetColor("_Tint", color);
            mesh = new Mesh { name = "Trail" };
            mesh.MarkDynamic();
        }

        void LateUpdate()
        {
            if (!attacker || !mat || hitbox >= attacker.hitboxes.Length) return;
            float now = Time.time;
            var ph = attacker.CurrentPhase;
            bool emit = attacker.Busy && attacker.Uses(hitbox) &&
                        (ph == MeleeAttacker.Phase.Active ||
                         (ph == MeleeAttacker.Phase.Windup && attacker.PhaseProgress > 0.9f) ||
                         (ph == MeleeAttacker.Phase.Recovery && attacker.PhaseTime < 0.05f));
            if (emit)
            {
                attacker.HitboxWorld(hitbox, out var a, out var b, out _);
                samples.Add(new Sample { a = Vector3.Lerp(a, b, hiltFrac), b = b, t = now });
            }
            while (samples.Count > 0 && now - samples[0].t > lifetime) samples.RemoveAt(0);
            if (samples.Count < 2) return;

            verts.Clear(); cols.Clear(); uvs.Clear(); tris.Clear();
            int n = samples.Count;
            for (int i = 0; i < n - 1; i++)
            {
                var p0 = samples[Mathf.Max(i - 1, 0)];
                var p1 = samples[i];
                var p2 = samples[i + 1];
                var p3 = samples[Mathf.Min(i + 2, n - 1)];
                int steps = i == n - 2 ? subdivisions + 1 : subdivisions;   // include the last point once
                for (int s = 0; s < steps; s++)
                {
                    float u = s / (float)subdivisions;
                    Vector3 a = CatmullRom(p0.a, p1.a, p2.a, p3.a, u);
                    Vector3 b = CatmullRom(p0.b, p1.b, p2.b, p3.b, u);
                    float age = (now - Mathf.Lerp(p1.t, p2.t, u)) / lifetime;
                    float fade = Mathf.Clamp01(1f - age);
                    fade *= fade * fade;   // fades fast: only the newest part is bright
                    verts.Add(a); cols.Add(new Color(1f, 1f, 1f, 0f)); uvs.Add(new Vector2(age, 0f));
                    verts.Add(b); cols.Add(new Color(1f, 1f, 1f, fade)); uvs.Add(new Vector2(age, 1f));
                }
            }
            for (int i = 0; i + 3 < verts.Count; i += 2)
            {
                tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
                tris.Add(i + 2); tris.Add(i + 1); tris.Add(i + 3);
            }
            mesh.Clear();
            mesh.SetVertices(verts);
            mesh.SetColors(cols);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            Graphics.RenderMesh(new RenderParams(mat) { shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false }, mesh, 0, Matrix4x4.identity);
        }

        static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            float t2 = t * t, t3 = t2 * t;
            return 0.5f * (2f * p1 + (p2 - p0) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (3f * p1 - p0 - 3f * p2 + p3) * t3);
        }

        void OnDestroy()
        {
            if (mesh) Destroy(mesh);
            if (mat) Destroy(mat);
        }
    }
}

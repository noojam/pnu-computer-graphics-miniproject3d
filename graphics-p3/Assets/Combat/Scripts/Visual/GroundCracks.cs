// Ground cuts for the space-cut skill.
//
// Open(): a straight crack starts at the player and races forward. Each frame the crack's line,
// width, glow and front distance are sent to the ground shader (global arrays), which clips the
// ground open along a jagged band and paints a hot rim. Under the opening sits a trench mesh
// (walls cooling from a blazing bottom to dark rock) that shows through the hole. Rock chunks are
// thrown up along the front as it travels. After a while the crack glows down and closes again.
using System.Collections.Generic;
using UnityEngine;

namespace Combat
{
    public class GroundCracks : MonoBehaviour
    {
        public const int Max = 4;

        public Material trenchMaterial;
        public Material debrisMaterial;
        public float frontSpeed = 110f;      // m/s the opening travels
        public float depth = 3.5f;
        public float healAfter = 9f;
        public float healTime = 2f;
        public int maxDebris = 140;

        static readonly int IdA = Shader.PropertyToID("_CrackA");
        static readonly int IdB = Shader.PropertyToID("_CrackB");
        static readonly int IdP = Shader.PropertyToID("_CrackP");
        static readonly int IdCount = Shader.PropertyToID("_CrackCount");
        static readonly int IdGlow = Shader.PropertyToID("_Glow");

        class Crack
        {
            public Vector3 a, dir;
            public float length, width, seed, born, front, nextDebris;
            public GameObject trench;
            public Material mat;
        }

        readonly Crack[] cracks = new Crack[Max];
        readonly Vector4[] A = new Vector4[Max], B = new Vector4[Max], P = new Vector4[Max];
        readonly List<(Transform t, float born, float size)> debris = new();
        Mesh chunk;

        void Awake()
        {
            Shader.SetGlobalVectorArray(IdA, A);
            Shader.SetGlobalVectorArray(IdB, B);
            Shader.SetGlobalVectorArray(IdP, P);
            Shader.SetGlobalFloat(IdCount, 0f);
            int rag = LayerMask.NameToLayer(DeathRagdoll.LayerName);
            if (rag >= 0 && Layers.Character >= 0) Physics.IgnoreLayerCollision(rag, Layers.Character, true);   // debris never blocks anyone
        }

        void OnDisable() => Shader.SetGlobalFloat(IdCount, 0f);

        /// <summary>Open a crack from origin along dir (flattened). Returns the time it reaches its end.</summary>
        public float Open(Vector3 origin, Vector3 dir, float length, float width)
        {
            dir.y = 0f;
            dir.Normalize();
            int slot = 0;
            for (int i = 0; i < Max; i++)
            {
                if (cracks[i] == null) { slot = i; break; }
                if (cracks[i].born < cracks[slot].born) slot = i;
            }
            Kill(slot);
            var c = new Crack
            {
                a = new Vector3(origin.x, 0f, origin.z), dir = dir, length = length, width = width,
                seed = Random.Range(0f, 50f), born = Time.time, nextDebris = 2f,
                mat = new Material(trenchMaterial),
            };
            c.trench = BuildTrench(c);
            cracks[slot] = c;
            return Time.time + length / frontSpeed;
        }

        void Kill(int i)
        {
            var c = cracks[i];
            if (c == null) return;
            if (c.trench) Destroy(c.trench);
            if (c.mat) Destroy(c.mat);
            cracks[i] = null;
        }

        void Update()
        {
            int n = 0;
            for (int i = 0; i < Max; i++)
            {
                var c = cracks[i];
                if (c == null) continue;
                float t = Time.time - c.born;
                c.front = Mathf.Min(c.length, t * frontSpeed);
                float heal = 1f - Mathf.SmoothStep(0f, 1f, (t - healAfter) / healTime);
                if (heal <= 0f) { Kill(i); continue; }
                float glow = 1.6f * Mathf.Exp(-t * 0.7f) + 0.3f;
                c.mat.SetFloat(IdGlow, 1f + 7f * glow);

                while (c.nextDebris < c.front && c.nextDebris < c.length - 3f)
                {
                    SpawnDebris(c, c.nextDebris);
                    c.nextDebris += 1.8f;
                }

                A[n] = new Vector4(c.a.x, 0f, c.a.z, 0f);
                Vector3 b = c.a + c.dir * c.length;
                B[n] = new Vector4(b.x, 0f, b.z, 0f);
                P[n] = new Vector4(c.width * heal, glow, c.seed, c.front);
                n++;
            }
            for (int i = n; i < Max; i++) P[i] = Vector4.zero;
            Shader.SetGlobalVectorArray(IdA, A);
            Shader.SetGlobalVectorArray(IdB, B);
            Shader.SetGlobalVectorArray(IdP, P);
            Shader.SetGlobalFloat(IdCount, n);

            // debris: shrink away after a few seconds
            for (int i = debris.Count - 1; i >= 0; i--)
            {
                var (tf, born, size) = debris[i];
                float age = Time.time - born;
                if (!tf) { debris.RemoveAt(i); continue; }
                if (age > 3f) tf.localScale = Vector3.one * size * Mathf.Clamp01(1f - (age - 3f) / 0.6f);
                if (age > 3.6f) { Destroy(tf.gameObject); debris.RemoveAt(i); }
            }
        }

        // trench under the opening: a U-shaped channel, wider at the top than the widest the hole gets
        GameObject BuildTrench(Crack c)
        {
            var verts = new List<Vector3>();
            var cols = new List<Color>();
            var tris = new List<int>();
            Vector3 perp = new(-c.dir.z, 0f, c.dir.x);
            // cross-section, from the left top to the right top: (offset across in widths, depth fraction, colour)
            var shape = new (float x, float y, Color col)[]
            {
                (-1.45f, 0f, new Color(0.07f, 0.055f, 0.05f, 0f)),
                (-1.05f, 0.35f, new Color(0.18f, 0.07f, 0.035f, 0.15f)),
                (-0.45f, 0.85f, new Color(0.9f, 0.3f, 0.07f, 0.8f)),
                (0f, 1f, new Color(1f, 0.42f, 0.1f, 1f)),
                (0.45f, 0.85f, new Color(0.9f, 0.3f, 0.07f, 0.8f)),
                (1.05f, 0.35f, new Color(0.18f, 0.07f, 0.035f, 0.15f)),
                (1.45f, 0f, new Color(0.07f, 0.055f, 0.05f, 0f)),
            };
            int ring = shape.Length;
            int steps = Mathf.CeilToInt(c.length / 0.6f);
            for (int s = 0; s <= steps; s++)
            {
                float along = c.length * s / steps;
                Vector3 centre = c.a + c.dir * along;
                float w = c.width * (1f + 0.15f * Mathf.PerlinNoise(along * 0.4f, c.seed));
                foreach (var (x, y, col) in shape)
                {
                    verts.Add(centre + perp * (x * w) - Vector3.up * (y * depth + 0.01f));
                    cols.Add(col);
                }
                if (s == 0) continue;
                int r0 = (s - 1) * ring, r1 = s * ring;
                for (int k = 0; k < ring - 1; k++)
                {
                    tris.Add(r0 + k); tris.Add(r1 + k); tris.Add(r0 + k + 1);
                    tris.Add(r0 + k + 1); tris.Add(r1 + k); tris.Add(r1 + k + 1);
                }
            }
            var mesh = new Mesh { name = "Trench", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(verts);
            mesh.SetColors(cols);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            var go = new GameObject("Trench");
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = c.mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        void SpawnDebris(Crack c, float along)
        {
            if (!debrisMaterial) return;
            Vector3 perp = new(-c.dir.z, 0f, c.dir.x);
            Vector3 at = c.a + c.dir * along;
            if (CombatFx.I) CombatFx.I.GroundBurst(at, c.dir);
            if (debris.Count >= maxDebris) return;
            if (chunk == null) chunk = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            int layer = LayerMask.NameToLayer(DeathRagdoll.LayerName);
            for (int k = 0; k < 2; k++)
            {
                float side = k == 0 ? -1f : 1f;
                float size = Random.Range(0.18f, 0.55f);
                var go = new GameObject("Debris");
                if (layer >= 0) go.layer = layer;
                go.transform.SetPositionAndRotation(at + perp * (side * (c.width + 0.25f)) + Vector3.up * 0.25f, Random.rotation);
                go.transform.localScale = Vector3.one * size;
                go.AddComponent<MeshFilter>().sharedMesh = chunk;
                go.AddComponent<MeshRenderer>().sharedMaterial = debrisMaterial;
                go.AddComponent<BoxCollider>();
                var rb = go.AddComponent<Rigidbody>();
                rb.mass = size * 10f;
                rb.interpolation = RigidbodyInterpolation.Interpolate;
                rb.linearVelocity = Vector3.up * Random.Range(4f, 9f) + perp * (side * Random.Range(1f, 3.5f)) + c.dir * Random.Range(-1f, 2f);
                rb.angularVelocity = Random.insideUnitSphere * 10f;
                debris.Add((go.transform, Time.time, size));
            }
        }
    }
}

// A ring of drifting stylised clouds around the arena, and the cloud half of the space-cut skill.
//
// Each cloud is one mesh: 6-10 squashed icospheres merged together (the cloud shader puffs the
// surface with noise). Cut(): every cloud ahead of the cut whose bounding sphere crosses the cut
// plane is split when the travelling cut reaches it: the cloud is duplicated, each copy clips away
// one side of the plane (the plane is handed to the shader in the cloud's object space), and the two
// halves drift apart with a glowing section that cools down. Later they drift back and merge.
using System.Collections.Generic;
using UnityEngine;

namespace Combat
{
    public class CloudField : MonoBehaviour
    {
        public Material material;
        public int count = 44;
        public int seed = 11;
        public Vector2 distance = new(110f, 320f);   // from the field centre
        public Vector2 height = new(24f, 68f);
        public Vector2 size = new(18f, 44f);
        public Vector3 wind = new(1.5f, 0f, 0.6f);   // m/s

        [Header("When cut")]
        public float splitDistance = 7f;   // each half moves this far from the plane
        public float splitTime = 0.7f;
        public float glowTime = 3.5f;
        public float healAfter = 11f;
        public float healTime = 3f;

        static readonly int CutPlane = Shader.PropertyToID("_CutPlane");
        static readonly int CutSide = Shader.PropertyToID("_CutSide");
        static readonly int CutGlow = Shader.PropertyToID("_CutGlow");

        class Cloud
        {
            public Transform tf;
            public MeshRenderer mr;
            public Vector3 pos;
            public float radius;
            public float cutAt = -1f, cutStart;
            public Vector3 planePoint, normal, slide;
            public Transform twin;
            public MeshRenderer twinMr;
        }

        readonly List<Cloud> clouds = new();
        MaterialPropertyBlock mpb;

        void Start()
        {
            mpb = new MaterialPropertyBlock();
            var rnd = new System.Random(seed);
            float R(Vector2 r) => r.x + (float)rnd.NextDouble() * (r.y - r.x);
            var sphere = Icosphere(2);
            for (int i = 0; i < count; i++)
            {
                float ang = (i + (float)rnd.NextDouble() * 0.6f) / count * Mathf.PI * 2f;
                float s = R(size);
                var go = new GameObject("Cloud " + i);
                go.transform.SetParent(transform, false);
                var pos = transform.position + new Vector3(Mathf.Sin(ang), 0f, Mathf.Cos(ang)) * R(distance) + Vector3.up * R(height);
                go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, (float)rnd.NextDouble() * 360f, 0f));
                go.AddComponent<MeshFilter>().sharedMesh = ClusterMesh(rnd, sphere, s);
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = material;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                clouds.Add(new Cloud { tf = go.transform, mr = mr, pos = pos, radius = s * 0.8f });
            }
        }

        void Update()
        {
            float dt = Time.deltaTime, now = Time.time;
            Vector3 centre = transform.position;
            foreach (var c in clouds)
            {
                c.pos += wind * dt;
                Vector3 flat = c.pos - centre;
                flat.y = 0f;
                if (flat.magnitude > distance.y + 40f && c.twin == null)       // drifted out: come back on the far side
                    c.pos = centre - flat * 0.92f + Vector3.up * (c.pos.y - centre.y);

                if (c.cutAt > 0f && c.twin == null && now >= c.cutAt) Split(c);
                if (c.twin != null) Animate(c, now);
                else c.tf.position = c.pos;
            }
        }

        /// <summary>Cut every cloud ahead of origin that the vertical plane through origin (normal n) crosses.
        /// The cut travels along forward at frontSpeed, so far clouds split later.</summary>
        public void Cut(Vector3 origin, Vector3 forward, Vector3 normal, float frontSpeed)
        {
            foreach (var c in clouds)
            {
                if (c.twin != null || c.cutAt > 0f) continue;
                Vector3 rel = c.pos - origin;
                float along = Vector3.Dot(rel, forward);
                if (along <= 0f || Mathf.Abs(Vector3.Dot(rel, normal)) > c.radius) continue;
                c.cutAt = Time.time + along / frontSpeed;
                c.planePoint = origin;
                c.normal = normal;
                c.slide = Vector3.up * (Random.value < 0.5f ? 1.5f : -1.5f);
            }
        }

        void Split(Cloud c)
        {
            var twin = Instantiate(c.tf.gameObject, transform);
            twin.name = c.tf.name + " (cut)";
            c.twin = twin.transform;
            c.twinMr = twin.GetComponent<MeshRenderer>();
            c.cutStart = Time.time;

            // the world plane in the cloud's object space (both halves share the mesh and the rotation)
            Vector3 nOS = Quaternion.Inverse(c.tf.rotation) * c.normal;
            float dOS = Vector3.Dot(nOS, c.tf.InverseTransformPoint(c.planePoint));
            SetCut(c.mr, nOS, dOS, +1f, 1f);
            SetCut(c.twinMr, nOS, dOS, -1f, 1f);
        }

        void Animate(Cloud c, float now)
        {
            float t = now - c.cutStart;
            float open = Smooth(t / splitTime) * (1f - Smooth((t - healAfter) / healTime));
            Vector3 off = c.normal * (splitDistance * open) + c.slide * open;
            c.tf.position = c.pos + off;
            c.twin.position = c.pos - off;
            float glow = Mathf.Exp(-t * 3f / glowTime);
            SetGlow(c.mr, glow);
            SetGlow(c.twinMr, glow);

            if (t < healAfter + healTime) return;
            Destroy(c.twin.gameObject);    // merged again
            c.twin = null;
            c.twinMr = null;
            c.cutAt = -1f;
            c.mr.SetPropertyBlock(null);
            c.tf.position = c.pos;
        }

        void SetCut(MeshRenderer r, Vector3 n, float d, float side, float glow)
        {
            mpb.Clear();
            mpb.SetVector(CutPlane, new Vector4(n.x, n.y, n.z, d));
            mpb.SetFloat(CutSide, side);
            mpb.SetFloat(CutGlow, glow);
            r.SetPropertyBlock(mpb);
        }

        void SetGlow(MeshRenderer r, float glow)
        {
            r.GetPropertyBlock(mpb);
            mpb.SetFloat(CutGlow, glow);
            r.SetPropertyBlock(mpb);
        }

        static float Smooth(float x) => Mathf.SmoothStep(0f, 1f, x);

        // ------------------------------------------------------------------ meshes
        static Mesh ClusterMesh(System.Random rnd, Mesh sphere, float s)
        {
            float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
            int k = 6 + rnd.Next(5);
            var parts = new CombineInstance[k];
            for (int i = 0; i < k; i++)
            {
                var c = new Vector3(R(-0.5f, 0.5f) * s, R(0f, 0.18f) * s, R(-0.28f, 0.28f) * s);
                float r = R(0.22f, 0.38f) * s * (1f - 0.45f * Mathf.Abs(c.x) / s);   // bigger in the middle
                parts[i] = new CombineInstance { mesh = sphere, transform = Matrix4x4.TRS(c, Quaternion.identity, new Vector3(r, r * 0.72f, r)) };
            }
            var m = new Mesh { name = "Cloud", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            m.CombineMeshes(parts, true, true);
            m.RecalculateBounds();
            return m;
        }

        /// <summary>Unit icosphere (radius 1) with smooth normals.</summary>
        public static Mesh Icosphere(int subdivisions)
        {
            float t = (1f + Mathf.Sqrt(5f)) / 2f;
            var v = new List<Vector3>
            {
                new(-1, t, 0), new(1, t, 0), new(-1, -t, 0), new(1, -t, 0),
                new(0, -1, t), new(0, 1, t), new(0, -1, -t), new(0, 1, -t),
                new(t, 0, -1), new(t, 0, 1), new(-t, 0, -1), new(-t, 0, 1),
            };
            for (int i = 0; i < v.Count; i++) v[i] = v[i].normalized;
            var f = new List<int>
            {
                0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
            };
            var cache = new Dictionary<long, int>();
            int Mid(int a, int b)
            {
                long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                if (cache.TryGetValue(key, out int idx)) return idx;
                v.Add(((v[a] + v[b]) * 0.5f).normalized);
                cache[key] = v.Count - 1;
                return v.Count - 1;
            }
            for (int s = 0; s < subdivisions; s++)
            {
                var g = new List<int>(f.Count * 4);
                for (int i = 0; i < f.Count; i += 3)
                {
                    int a = f[i], b = f[i + 1], c = f[i + 2];
                    int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                    g.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
                }
                f = g;
            }
            var m = new Mesh { name = "Icosphere" };
            m.SetVertices(v);
            m.SetNormals(v);
            m.SetTriangles(f, 0);
            m.RecalculateBounds();
            return m;
        }
    }
}

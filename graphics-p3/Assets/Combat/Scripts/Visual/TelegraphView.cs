// Ground warnings for attacks that define a Telegraph: while an attacker winds up, the area it is
// about to hit is drawn on the ground (circle, cone or box), and an inner fill grows with the
// windup so the player can read when it fires. It flashes brighter while the attack is live.
// One mesh per frame (triangles + outline lines), drawn with the vertex-colour line material.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Combat
{
    [DefaultExecutionOrder(95)]   // after attackers updated their aim / telegraph pose
    public class TelegraphView : MonoBehaviour
    {
        public Material material;
        public bool show = true;
        [Range(8, 96)] public int segments = 48;
        public float groundHeight = 0.04f;

        static readonly Color Area = new(1f, 0.2f, 0.05f, 0.25f);
        static readonly Color Fill = new(1f, 0.3f, 0.05f, 0.45f);
        static readonly Color Edge = new(1f, 0.35f, 0.1f, 1f);
        static readonly Color Live = new(1f, 0.05f, 0.02f, 0.6f);

        Mesh mesh;
        readonly List<Vector3> verts = new();
        readonly List<Color> cols = new();
        readonly List<int> tris = new();
        readonly List<int> lines = new();

        void LateUpdate()
        {
            if (!show || !material) return;
            verts.Clear(); cols.Clear(); tris.Clear(); lines.Clear();

            foreach (var atk in MeleeAttacker.All)
            {
                var a = atk.Current;
                if (a == null || a.telegraph.shape == TelegraphShape.None) continue;
                bool windup = atk.CurrentPhase == MeleeAttacker.Phase.Windup;
                bool live = atk.CurrentPhase == MeleeAttacker.Phase.Active;
                if (!windup && !live) continue;

                var tg = a.telegraph;
                Pose pose = atk.TelegraphPose;
                Vector3 origin = tg.anchor == TelegraphAnchor.Landing ? atk.TargetPoint : pose.position;
                Quaternion rot = Quaternion.Euler(0f, pose.rotation.eulerAngles.y, 0f);
                Vector3 o = origin + rot * tg.offset;
                o.y = groundHeight;
                Vector3 fwd = rot * Vector3.forward;

                float p = windup ? atk.PhaseProgress : 1f;
                float pulse = 0.75f + 0.25f * Mathf.Sin(Time.time * 18f);
                Color area = live ? Live : Area;
                Color edge = Edge;
                edge.a *= windup ? pulse : 1f;

                switch (tg.shape)
                {
                    case TelegraphShape.Circle:
                        Sector(o, fwd, tg.size, 360f, area, edge, true);
                        Sector(o, fwd, tg.size - 0.06f, 360f, Color.clear, edge, true);   // second outline: thicker edge
                        if (windup) Sector(o, fwd, tg.size * p, 360f, Fill, Color.clear, false);
                        break;
                    case TelegraphShape.Cone:
                        Sector(o, fwd, tg.size, tg.width, area, edge, true);
                        Sector(o, fwd, tg.size - 0.06f, tg.width, Color.clear, edge, true);
                        if (windup) Sector(o, fwd, tg.size * p, tg.width, Fill, Color.clear, false);
                        break;
                    case TelegraphShape.Box:
                        Box(o, fwd, tg.size, tg.width, area, edge, true);
                        Box(o, fwd, tg.size - 0.06f, tg.width - 0.12f, Color.clear, edge, true);
                        if (windup) Box(o, fwd, tg.size * p, tg.width, Fill, Color.clear, false);
                        break;
                }
            }

            if (verts.Count == 0) return;
            if (mesh == null) mesh = new Mesh { name = "Telegraphs", indexFormat = IndexFormat.UInt32 };
            mesh.Clear();
            mesh.subMeshCount = 2;
            mesh.SetVertices(verts);
            mesh.SetColors(cols);
            mesh.SetIndices(tris, MeshTopology.Triangles, 0, false);
            mesh.SetIndices(lines, MeshTopology.Lines, 1, false);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 10000f);
            var rp = new RenderParams(material) { worldBounds = mesh.bounds, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
            Graphics.RenderMesh(rp, mesh, 0, Matrix4x4.identity);
            Graphics.RenderMesh(rp, mesh, 1, Matrix4x4.identity);
        }

        void OnDestroy()
        {
            if (mesh) Destroy(mesh);
        }

        int V(Vector3 p, Color c)
        {
            verts.Add(p);
            cols.Add(c);
            return verts.Count - 1;
        }

        // filled fan from the centre (a full circle when angle = 360), optional outline
        void Sector(Vector3 o, Vector3 fwd, float radius, float angle, Color fill, Color edge, bool outline)
        {
            if (radius <= 0.01f) return;
            int n = Mathf.Max(4, Mathf.CeilToInt(segments * angle / 360f));
            float start = -angle * 0.5f;
            int centre = V(o, fill);
            int first = -1, prev = -1;
            Vector3 prevP = default, firstP = default;
            for (int i = 0; i <= n; i++)
            {
                Vector3 p = o + Quaternion.AngleAxis(start + angle * i / n, Vector3.up) * fwd * radius;
                int idx = V(p, fill);
                if (prev >= 0) { tris.Add(centre); tris.Add(prev); tris.Add(idx); }
                if (outline && i > 0) Line(prevP, p, edge);
                if (i == 0) { first = idx; firstP = p; }
                prev = idx;
                prevP = p;
            }
            if (outline && angle < 359f) { Line(o, firstP, edge); Line(o, prevP, edge); }
        }

        void Box(Vector3 o, Vector3 fwd, float length, float width, Color fill, Color edge, bool outline)
        {
            if (length <= 0.01f) return;
            Vector3 right = Vector3.Cross(Vector3.up, fwd) * (width * 0.5f);
            Vector3 p0 = o - right, p1 = o + right, p2 = o + right + fwd * length, p3 = o - right + fwd * length;
            int a = V(p0, fill), b = V(p1, fill), c = V(p2, fill), d = V(p3, fill);
            tris.Add(a); tris.Add(c); tris.Add(b);
            tris.Add(a); tris.Add(d); tris.Add(c);
            if (!outline) return;
            Line(p0, p1, edge); Line(p1, p2, edge); Line(p2, p3, edge); Line(p3, p0, edge);
        }

        void Line(Vector3 a, Vector3 b, Color c)
        {
            lines.Add(V(a, c));
            lines.Add(V(b, c));
        }
    }
}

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

        // ---------------------------------------------------------------- marks from delayed hazards
        // Added every frame by whoever owns them (GroundHazards, in Update), drawn and cleared here.
        enum MarkKind { Countdown, Wave, Danger, Lane }
        struct Mark { public Vector3 centre, end; public float radius, fill, width; public MarkKind kind; }
        static readonly List<Mark> marks = new();
        static readonly Color ClockArea = new(1f, 0.78f, 0.15f, 0.18f);
        static readonly Color ClockFill = new(1f, 0.72f, 0.1f, 0.42f);
        static readonly Color ClockEdge = new(1f, 0.85f, 0.3f, 1f);
        static readonly Color WaveBand = new(1f, 0.85f, 0.35f, 0.55f);

        /// <summary>A countdown circle: outline, twelve hour ticks, and a fill that sweeps clockwise
        /// from 12 o'clock (world north) like a clock hand as fill goes 0 -> 1.</summary>
        public static void Countdown(Vector3 centre, float radius, float fill) =>
            marks.Add(new Mark { centre = centre, radius = radius, fill = Mathf.Clamp01(fill), kind = MarkKind.Countdown });

        /// <summary>A travelling ground wave: a flat band from radius - width/2 to radius + width/2.</summary>
        public static void Wave(Vector3 centre, float radius, float width) =>
            marks.Add(new Mark { centre = centre, radius = radius, width = width, kind = MarkKind.Wave });

        /// <summary>Where something is about to land (a falling box, a diving monster): the same orange
        /// circle as an attack's warning, filling up as fill goes 0 -> 1.</summary>
        public static void Danger(Vector3 centre, float radius, float fill) =>
            marks.Add(new Mark { centre = centre, radius = radius, fill = Mathf.Clamp01(fill), kind = MarkKind.Danger });

        /// <summary>A straight lane that is about to be crossed (a dash): a strip from a to b, filling
        /// from a towards b as fill goes 0 -> 1.</summary>
        public static void Lane(Vector3 a, Vector3 b, float width, float fill) =>
            marks.Add(new Mark { centre = a, end = b, width = width, fill = Mathf.Clamp01(fill), kind = MarkKind.Lane });

        void DrawMarks()
        {
            foreach (var m in marks)
            {
                Vector3 o = new(m.centre.x, groundHeight + 0.01f, m.centre.z);
                if (m.kind == MarkKind.Wave) { Annulus(o, Mathf.Max(0f, m.radius - m.width * 0.5f), m.radius + m.width * 0.5f, WaveBand); continue; }
                if (m.kind == MarkKind.Danger || m.kind == MarkKind.Lane)
                {
                    Color dEdge = Edge;
                    dEdge.a *= 0.75f + 0.25f * Mathf.Sin(Time.time * 18f);
                    if (m.kind == MarkKind.Danger)
                    {
                        Sector(o, Vector3.forward, m.radius, 360f, Area, dEdge, true);
                        Sector(o, Vector3.forward, m.radius - 0.06f, 360f, Color.clear, dEdge, true);
                        Sector(o, Vector3.forward, m.radius * m.fill, 360f, m.fill >= 1f ? Live : Fill, Color.clear, false);
                    }
                    else
                    {
                        Vector3 e = new(m.end.x, o.y, m.end.z);
                        Vector3 d = e - o;
                        float len = d.magnitude;
                        if (len < 0.05f) continue;
                        d /= len;
                        Box(o, d, len, m.width, Area, dEdge, true);
                        Box(o, d, len * m.fill, m.width, m.fill >= 1f ? Live : Fill, Color.clear, false);
                    }
                    continue;
                }
                bool late = m.fill > 0.75f;   // last quarter: flash
                Color edge = ClockEdge;
                if (late) edge.a *= 0.6f + 0.4f * Mathf.Sin(Time.time * 30f);
                Sector(o, Vector3.forward, m.radius, 360f, ClockArea, edge, true);
                float angle = 360f * m.fill;
                if (angle > 1f)
                    Sector(o, Quaternion.AngleAxis(angle * 0.5f, Vector3.up) * Vector3.forward, m.radius, angle, late ? Live : ClockFill, Color.clear, false);
                Line(o, o + Quaternion.AngleAxis(angle, Vector3.up) * Vector3.forward * m.radius, edge);   // the hand
                for (int h = 0; h < 12; h++)
                {
                    Vector3 d = Quaternion.AngleAxis(h * 30f, Vector3.up) * Vector3.forward;
                    Line(o + d * (m.radius * (h == 0 ? 0.7f : 0.85f)), o + d * m.radius, edge);
                }
            }
            marks.Clear();
        }

        void Annulus(Vector3 o, float r0, float r1, Color c)
        {
            if (r1 <= 0.01f) return;
            int n = segments * 2, first = verts.Count;
            for (int i = 0; i <= n; i++)
            {
                Vector3 d = Quaternion.AngleAxis(360f * i / n, Vector3.up) * Vector3.forward;
                V(o + d * r0, c);
                V(o + d * r1, c);
                if (i == 0) continue;
                int a = first + 2 * (i - 1), b = a + 1, a2 = a + 2, b2 = a + 3;
                tris.Add(a); tris.Add(b); tris.Add(a2);
                tris.Add(a2); tris.Add(b); tris.Add(b2);
            }
        }

        void LateUpdate()
        {
            if (!show || !material) { marks.Clear(); return; }
            verts.Clear(); cols.Clear(); tris.Clear(); lines.Clear();
            DrawMarks();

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
                float scale = atk.transform.lossyScale.x;   // a grown boss hits further
                Vector3 o = origin + rot * (tg.offset * scale);
                float size = tg.size * scale, boxWidth = tg.width * scale;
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
                        Sector(o, fwd, size, 360f, area, edge, true);
                        Sector(o, fwd, size - 0.06f, 360f, Color.clear, edge, true);   // second outline: thicker edge
                        if (windup) Sector(o, fwd, size * p, 360f, Fill, Color.clear, false);
                        break;
                    case TelegraphShape.Cone:
                        Sector(o, fwd, size, tg.width, area, edge, true);
                        Sector(o, fwd, size - 0.06f, tg.width, Color.clear, edge, true);
                        if (windup) Sector(o, fwd, size * p, tg.width, Fill, Color.clear, false);
                        break;
                    case TelegraphShape.Box:
                        Box(o, fwd, size, boxWidth, area, edge, true);
                        Box(o, fwd, size - 0.06f, boxWidth - 0.12f, Color.clear, edge, true);
                        if (windup) Box(o, fwd, size * p, boxWidth, Fill, Color.clear, false);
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

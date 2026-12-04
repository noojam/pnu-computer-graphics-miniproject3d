// Mirror Self's glass: glowing cracks that appear in the second phase, and its death. Instead of
// falling as a ragdoll it shatters: the body disappears in a flash and a burst of chrome shards
// (small rigid bodies) flies out from where its parts were, tumbles over the floor and fades.
using System.Collections.Generic;
using UnityEngine;

namespace Combat
{
    [RequireComponent(typeof(Health))]
    public class MirrorShatter : MonoBehaviour
    {
        public Material shardMaterial;
        [Tooltip("Crack lines, hidden until the second phase")]
        public Renderer[] cracks = System.Array.Empty<Renderer>();
        public int shards = 46;
        public float shardLife = 5f;
        [ColorUsage(false, true)] public Color flashColor = new(1.6f, 1.2f, 2.6f);

        Renderer[] body;
        readonly List<GameObject> live = new();

        void Awake()
        {
            var all = new List<Renderer>(GetComponentsInChildren<Renderer>());
            all.RemoveAll(r => System.Array.IndexOf(cracks, r) >= 0 || r is TrailRenderer || r is ParticleSystemRenderer);
            body = all.ToArray();
            var h = GetComponent<Health>();
            h.Died += Shatter;
            h.Revived += Restore;
            SetCracks(false);
        }

        void OnDestroy()
        {
            foreach (var g in live) if (g) Destroy(g);
        }

        public void SetCracks(bool on)
        {
            foreach (var r in cracks) if (r) r.enabled = on;
        }

        /// <summary>Hide the whole body (it went into a mirror) or show it again.</summary>
        public void SetVisible(bool on, bool withCracks = false)
        {
            foreach (var r in body) if (r) r.enabled = on;
            SetCracks(on && withCracks);
        }

        void Shatter()
        {
            Vector3 centre = transform.position + Vector3.up * 1.0f;
            int layer = LayerMask.NameToLayer(DeathRagdoll.LayerName);
            var parts = new List<Renderer>();
            foreach (var r in body) if (r && r.enabled && r is MeshRenderer) parts.Add(r);
            for (int i = 0; i < shards && parts.Count > 0; i++)
            {
                var src = parts[Random.Range(0, parts.Count)];
                var bounds = src.bounds;
                Vector3 p = bounds.center + Vector3.Scale(bounds.extents, Random.insideUnitSphere) * 0.8f;
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = "Mirror Shard";
                if (layer >= 0) go.layer = layer;
                go.transform.SetPositionAndRotation(p, Random.rotation);
                go.transform.localScale = new Vector3(Random.Range(0.05f, 0.16f), Random.Range(0.05f, 0.18f), 0.015f);
                var mr = go.GetComponent<MeshRenderer>();
                mr.sharedMaterial = shardMaterial ? shardMaterial : src.sharedMaterial;
                var rb = go.AddComponent<Rigidbody>();
                rb.mass = 0.15f;
                Vector3 out_ = p - centre;
                out_.y = 0f;
                out_ = out_.sqrMagnitude > 1e-4f ? out_.normalized : Random.onUnitSphere;
                rb.linearVelocity = out_ * Random.Range(1.5f, 4.5f) + Vector3.up * Random.Range(1.5f, 4f);
                rb.angularVelocity = Random.insideUnitSphere * 18f;
                live.Add(go);
                Destroy(go, shardLife + Random.Range(0f, 1.5f));
            }
            foreach (var r in body) if (r) r.enabled = false;
            SetCracks(false);

            var fx = CombatFx.I;
            if (fx)
            {
                fx.Flash(centre, 3.5f, flashColor);
                fx.Sparks(centre, Vector3.up, 30, new Color(flashColor.r, flashColor.g, flashColor.b) * 0.6f, 7f);
                fx.Play(ProceduralSfx.Cut, 0.9f, 1.4f);
                fx.Play(ProceduralSfx.HeavyHit, 0.8f, 1.6f);
            }
        }

        void Restore()
        {
            foreach (var g in live) if (g) Destroy(g);
            live.Clear();
            foreach (var r in body) if (r) r.enabled = true;
            SetCracks(false);
        }
    }
}

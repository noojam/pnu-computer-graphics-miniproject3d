// Hit feedback in one place: particle bursts, impact flashes, camera shake and sound.
// Listens to every MeleeAttacker (landed, dodged, swing) so no gameplay code has to know about it.
//
//   sparks   stretched additive particles flying along the blade's motion
//   flash    a short bright billboard at the contact point (blooms)
//   embers   slow glowing motes (skill charge, cut)
//   dust     soft alpha puffs (ground burst along the cut)
// Particle colours are 8-bit; the materials' HDR tint lifts them above 1 so bloom catches them.
using UnityEngine;

namespace Combat
{
    public class CombatFx : MonoBehaviour
    {
        public static CombatFx I { get; private set; }

        public Material additive;
        public Material alphaBlend;
        [Range(0f, 1f)] public float volume = 0.8f;

        ParticleSystem sparks, flash, embers, dust;
        AudioSource voice;

        void Awake()
        {
            I = this;
            var dot = SoftDot(64);
            var add = new Material(additive) { mainTexture = dot };
            var alpha = new Material(alphaBlend) { mainTexture = dot };
            sparks = MakeSystem("Sparks", add, ParticleSystemRenderMode.Stretch, 1.6f, 0.95f);
            flash = MakeSystem("Flash", add, ParticleSystemRenderMode.Billboard, 0f, 0.6f);
            embers = MakeSystem("Embers", add, ParticleSystemRenderMode.Billboard, -0.15f, 0.9f);
            dust = MakeSystem("Dust", alpha, ParticleSystemRenderMode.Billboard, -0.02f, 1f);
            var sz = flash.sizeOverLifetime;
            sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.6f, 1f, 1.4f));
            var dz = dust.sizeOverLifetime;
            dz.enabled = true;
            dz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.5f, 1f, 1.6f));

            voice = gameObject.AddComponent<AudioSource>();
            voice.playOnAwake = false;
            voice.spatialBlend = 0f;
            ProceduralSfx.Init();

            MeleeAttacker.AnyLanded += OnLanded;
            MeleeAttacker.AnyDodged += OnDodged;
            MeleeAttacker.AnySwing += OnSwing;
        }

        void OnDestroy()
        {
            MeleeAttacker.AnyLanded -= OnLanded;
            MeleeAttacker.AnyDodged -= OnDodged;
            MeleeAttacker.AnySwing -= OnSwing;
            if (I == this) I = null;
        }

        // ------------------------------------------------------------------ reactions
        void OnLanded(MeleeAttacker atk, Health target, HitInfo hit)
        {
            float k = Mathf.Max(0.5f, hit.impact);
            bool byPlayer = atk.GetComponent<PlayerController>();
            bool onPlayer = target.GetComponent<PlayerController>();
            Color hot = onPlayer ? new Color(1f, 0.25f, 0.2f) : new Color(1f, 0.62f, 0.25f);
            Sparks(hit.point, hit.direction, Mathf.RoundToInt(16 * k), hot, 5f + 3f * k);
            Sparks(hit.point, -hit.direction, Mathf.RoundToInt(5 * k), Color.white, 3f);
            Flash(hit.point, 0.7f + 0.45f * k, onPlayer ? new Color(1f, 0.5f, 0.45f) : new Color(1f, 0.92f, 0.8f));
            if (ThirdPersonCamera.Instance)
                ThirdPersonCamera.Instance.Shake(onPlayer ? 0.32f * k : byPlayer ? 0.16f * k : 0.08f * k);
            Play(k >= 1.9f ? ProceduralSfx.HeavyHit : ProceduralSfx.Hit, Mathf.Clamp01(0.55f + 0.2f * k), Random.Range(0.92f, 1.08f));
        }

        void OnDodged(MeleeAttacker atk, Health target, HitInfo hit)
        {
            Sparks(hit.point, Vector3.up, 10, new Color(0.45f, 0.85f, 1f), 3f);
            Play(ProceduralSfx.Dodge, 0.6f, 1f);
        }

        void OnSwing(MeleeAttacker atk)
        {
            bool player = atk.GetComponent<PlayerController>();
            var cam = ThirdPersonCamera.Instance;
            float d = cam ? Vector3.Distance(cam.transform.position, atk.transform.position) : 5f;
            float v = (player ? 0.5f : 0.45f) * Mathf.Clamp01(1.2f - d / 30f);
            bool big = atk.Current != null && atk.Current.impact >= 1.9f;
            if (v > 0.02f) Play(big ? ProceduralSfx.BigWhoosh : ProceduralSfx.Whoosh, v, Random.Range(0.9f, 1.15f));
        }

        // ------------------------------------------------------------------ emitters
        public void Sparks(Vector3 at, Vector3 dir, int count, Color c, float speed)
        {
            if (dir.sqrMagnitude < 1e-6f) dir = Vector3.up;
            dir.Normalize();
            var p = new ParticleSystem.EmitParams { startColor = c };
            for (int i = 0; i < count; i++)
            {
                p.position = at;
                p.velocity = (dir + Random.insideUnitSphere * 0.9f).normalized * (speed * Random.Range(0.35f, 1.2f));
                p.startSize = Random.Range(0.025f, 0.07f);
                p.startLifetime = Random.Range(0.18f, 0.45f);
                sparks.Emit(p, 1);
            }
        }

        public void Flash(Vector3 at, float size, Color c)
        {
            flash.Emit(new ParticleSystem.EmitParams { position = at, startSize = size, startLifetime = 0.11f, startColor = c, velocity = Vector3.zero }, 1);
        }

        public void Embers(Vector3 at, int count, Color c, float spread, float speed)
        {
            var p = new ParticleSystem.EmitParams { startColor = c };
            for (int i = 0; i < count; i++)
            {
                p.position = at + Random.insideUnitSphere * spread;
                p.velocity = Random.insideUnitSphere * speed + Vector3.up * speed;
                p.startSize = Random.Range(0.05f, 0.14f);
                p.startLifetime = Random.Range(0.8f, 1.8f);
                embers.Emit(p, 1);
            }
        }

        /// <summary>Motes that fly in and gather at a point (charging).</summary>
        public void Gather(Vector3 at, int count, Color c, float radius, float time)
        {
            var p = new ParticleSystem.EmitParams { startColor = c };
            for (int i = 0; i < count; i++)
            {
                Vector3 from = Random.onUnitSphere * radius;
                p.position = at + from;
                p.velocity = -from / time;
                p.startSize = Random.Range(0.04f, 0.1f);
                p.startLifetime = time;
                embers.Emit(p, 1);
            }
        }

        public void Dust(Vector3 at, int count, float size)
        {
            var p = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                p.position = at + new Vector3(Random.Range(-0.6f, 0.6f), 0.2f, Random.Range(-0.6f, 0.6f));
                p.velocity = new Vector3(Random.Range(-1.2f, 1.2f), Random.Range(0.6f, 2.2f), Random.Range(-1.2f, 1.2f));
                p.startSize = size * Random.Range(0.7f, 1.3f);
                p.startLifetime = Random.Range(1.2f, 2.2f);
                p.startColor = new Color(0.55f, 0.47f, 0.38f, Random.Range(0.35f, 0.6f));
                dust.Emit(p, 1);
            }
        }

        /// <summary>A burst where the travelling ground cut passes.</summary>
        public void GroundBurst(Vector3 at, Vector3 dir)
        {
            Dust(at, 3, 1.6f);
            Embers(at + Vector3.up * 0.2f, 4, new Color(1f, 0.55f, 0.2f), 0.5f, 2.5f);
        }

        public void Play(AudioClip clip, float vol, float pitch)
        {
            if (!clip || !voice) return;
            voice.pitch = pitch;
            voice.PlayOneShot(clip, vol * volume);
        }

        // ------------------------------------------------------------------ setup
        ParticleSystem MakeSystem(string n, Material m, ParticleSystemRenderMode mode, float gravity, float fadeFrom)
        {
            var go = new GameObject(n);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.duration = 1f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 3000;
            main.gravityModifier = gravity;
            main.startSpeed = 0f;
            var em = ps.emission;
            em.enabled = false;
            var sh = ps.shape;
            sh.enabled = false;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, fadeFrom * 0.5f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = m;
            r.renderMode = mode;
            if (mode == ParticleSystemRenderMode.Stretch) { r.velocityScale = 0.045f; r.lengthScale = 1.5f; }
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            ps.Play();
            return ps;
        }

        static Texture2D SoftDot(int n)
        {
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            float c = (n - 1) / 2f;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float r = Vector2.Distance(new Vector2(x, y), new Vector2(c, c)) / c;
                    float a = Mathf.Clamp01(1f - r);
                    a = a * a * (3f - 2f * a);
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }
    }
}

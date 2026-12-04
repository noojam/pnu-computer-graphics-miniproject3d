// Delayed area attacks that stay on the ground after the boss has cast them (the Deadline Clock).
//
//   bomb   a countdown circle: its fill sweeps once round like a clock hand over the fuse, then it
//          goes off and every body inside (a short vertical cylinder) is hit once
//   wave   a ring racing outward from a point. A body is hit where the ring's band crosses one of its
//          hurt capsules, unless the capsule is above the wave's height: jump it, or roll through it
//          (i-frames). Each wave hits a body at most once.
// Hits go through the owner's MeleeAttacker (i-frames, log, hit-stop, sparks like any swing).
// Everything pending is cleared when the owner dies or is reset.
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Combat
{
    [RequireComponent(typeof(MeleeAttacker), typeof(Health))]
    public class GroundHazards : MonoBehaviour
    {
        [Header("Countdown bombs")]
        public float bombDamage = 26f;
        public float bombImpact = 2f;
        [Header("Alarm waves")]
        public float waveDamage = 20f;
        public float waveImpact = 1.6f;
        [Tooltip("Band width (m) of a wave")]
        public float waveWidth = 0.9f;
        [Tooltip("Height (m) of a wave above the ground: body parts higher than this are not hit (jump it)")]
        public float waveHeight = 0.55f;

        class BombState { public Vector3 at; public float radius, born, fuse; }
        class WaveState { public Vector3 at; public float born, speed, maxRadius, radius, nextDust; public readonly HashSet<Health> done = new(); }

        readonly List<BombState> bombs = new();
        readonly List<WaveState> waves = new();
        MeleeAttacker attacker;
        Health self;
        ShockwaveFx fx;

        public int Pending => bombs.Count + waves.Count;

        void Awake()
        {
            attacker = GetComponent<MeleeAttacker>();
            self = GetComponent<Health>();
            fx = GetComponent<ShockwaveFx>();
            self.Died += Clear;
            self.Revived += Clear;
        }

        public void Clear()
        {
            StopAllCoroutines();
            bombs.Clear();
            waves.Clear();
        }

        /// <summary>One countdown circle at a point, going off after fuse seconds.</summary>
        public void Bomb(Vector3 at, float radius, float fuse) =>
            bombs.Add(new BombState { at = at, radius = radius, born = Time.time, fuse = fuse });

        /// <summary>count bombs, one every interval seconds, each where target() is at that moment.</summary>
        public void Countdown(int count, float interval, float radius, float fuse, Func<Vector3> target) =>
            StartCoroutine(Sequence(count, interval, () => Bomb(target(), radius, fuse)));

        /// <summary>One ring wave from a point, out to maxRadius at speed m/s.</summary>
        public void Wave(Vector3 at, float speed, float maxRadius) =>
            waves.Add(new WaveState { at = at, born = Time.time, speed = speed, maxRadius = maxRadius });

        /// <summary>count waves from wherever the owner stands, one every interval seconds.</summary>
        public void Waves(int count, float interval, float speed, float maxRadius) =>
            StartCoroutine(Sequence(count, interval, () => Wave(transform.position, speed, maxRadius)));

        IEnumerator Sequence(int count, float interval, Action spawn)
        {
            for (int i = 0; i < count; i++)
            {
                if (self.IsDead) yield break;
                spawn();
                if (i < count - 1) yield return new WaitForSeconds(interval);
            }
        }

        void Update()
        {
            float now = Time.time;
            for (int i = bombs.Count - 1; i >= 0; i--)
            {
                var b = bombs[i];
                float u = (now - b.born) / b.fuse;
                if (u < 1f) { TelegraphView.Countdown(b.at, b.radius, u); continue; }
                Explode(b);
                bombs.RemoveAt(i);
            }
            for (int i = waves.Count - 1; i >= 0; i--)
            {
                var w = waves[i];
                w.radius = (now - w.born) * w.speed;
                if (w.radius > w.maxRadius) { waves.RemoveAt(i); continue; }
                TelegraphView.Wave(w.at, w.radius, waveWidth);
                Sweep(w);
                if (now >= w.nextDust && CombatFx.I)   // a few puffs along the front
                {
                    w.nextDust = now + 0.06f;
                    float a = UnityEngine.Random.value * 360f;
                    CombatFx.I.Dust(w.at + Quaternion.AngleAxis(a, Vector3.up) * Vector3.forward * w.radius, 1, 0.8f);
                }
            }
        }

        void Explode(BombState b)
        {
            if (fx) fx.Burst(b.at, b.radius, false);
            Vector3 a = b.at + Vector3.up * 0.3f, top = b.at + Vector3.up * 1.6f;
            foreach (var body in Targets())
            {
                if (!body.Test(a, top, b.radius, out var point, out var bone, out var label)) continue;
                attacker.ApplyHit(body.Health, Hit(point, Flat(point - b.at), bone, label, bombDamage, bombImpact), "countdown");
            }
        }

        void Sweep(WaveState w)
        {
            float lo = w.radius - waveWidth * 0.5f, hi = w.radius + waveWidth * 0.5f;
            float top = w.at.y + waveHeight;
            foreach (var body in Targets())
            {
                if (w.done.Contains(body.Health)) continue;
                for (int i = 0; i < body.capsules.Length; i++)
                {
                    body.World(i, out var a, out var b, out float r);
                    if (Mathf.Min(a.y, b.y) - r > top) continue;   // above the wave
                    float da = FlatDist(a, w.at), db = FlatDist(b, w.at);
                    if (Mathf.Max(da, db) + r < lo || Mathf.Min(da, db) - r > hi) continue;   // not on the band
                    Vector3 point = a.y < b.y ? a : b;
                    w.done.Add(body.Health);   // dodged or hit: this wave is done with the body
                    attacker.ApplyHit(body.Health, Hit(point, Flat(point - w.at), body.capsules[i].bone, body.capsules[i].label,
                                                       waveDamage, waveImpact), "alarm wave");
                    break;
                }
            }
        }

        IEnumerable<Hurtboxes> Targets()
        {
            for (int k = Hurtboxes.All.Count - 1; k >= 0; k--)
            {
                var body = Hurtboxes.All[k];
                if (!body || !body.Health || body.Health == self || body.Health.IsDead) continue;
                if (body.GetComponent<AI.EnemyBrain>()) continue;   // bosses don't hurt each other
                yield return body;
            }
        }

        static HitInfo Hit(Vector3 point, Vector3 dir, Bone bone, string label, float damage, float impact) => new()
        {
            damage = damage, impact = impact, point = point, direction = dir, bone = bone, partName = label,
        };

        static float FlatDist(Vector3 p, Vector3 c) => new Vector2(p.x - c.x, p.z - c.z).magnitude;

        static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward;
        }
    }
}

// Shots a boss fires or throws: glowing bolts, flying memos, falling file boxes, a thrown sword.
// Each shot is a small primitive moved here every frame and tested against the hurt capsules of the
// player's side (swept from its last position, so a fast shot can't skip through a body). Hits go
// through the owner's MeleeAttacker like a swing (i-frames, hit-stop, log, effects).
//
//   Straight   flies along a fixed velocity                  Homing   turns towards the player a little
//   Lob        arcs (or drops) onto a point on the ground; a danger circle marks the spot, bursts there
//   Boomerang  flies out to a point and comes back to a moving point (the thrower's hand); hits both ways
//
// A shot that hits (or is rolled through) is done with that body: a roll through a bolt dodges it.
// Everything in flight is removed when the owner dies or is reset.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Combat
{
    [RequireComponent(typeof(MeleeAttacker), typeof(Health))]
    public class Projectiles : MonoBehaviour
    {
        public enum Kind { Straight, Homing, Lob, Boomerang }

        public class Shot
        {
            public Kind kind;
            public Transform visual;
            public string label = "shot";
            public Vector3 pos, vel, start, target;
            public float radius, damage, impact, born, life, turnRate, arc, flight, blast, speed;
            public Vector3 spinAxis;        // world axis
            public float spin;              // deg/s about spinAxis (0: the visual faces where it flies)
            public bool keepVisual;         // don't destroy the visual when the shot ends (onEnd takes it)
            public bool returning;
            public Func<Vector3> home;      // boomerang: where it comes back to
            public Action<Shot> onEnd;
            public readonly HashSet<Health> done = new();
        }

        readonly List<Shot> shots = new();
        MeleeAttacker attacker;
        Health self;
        ShockwaveFx shock;

        public int Count => shots.Count;
        public IReadOnlyList<Shot> Live => shots;

        void Awake()
        {
            attacker = GetComponent<MeleeAttacker>();
            self = GetComponent<Health>();
            shock = GetComponent<ShockwaveFx>();
            self.Died += Clear;
            self.Revived += Clear;
        }

        void OnDestroy() => Clear();

        public void Clear()
        {
            foreach (var s in shots) End(s);
            shots.Clear();
        }

        /// <summary>A primitive without a collider and without shadows, for a shot's look.</summary>
        public static Transform Visual(PrimitiveType type, Material m, Vector3 size, int layer = 0)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = "Shot";
            go.layer = layer;
            var col = go.GetComponent<Collider>();
            if (col) Destroy(col);
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.transform.localScale = size;
            return go.transform;
        }

        Shot Add(Shot s)
        {
            s.born = Time.time;
            s.start = s.pos;
            if (s.visual) s.visual.position = s.pos;
            shots.Add(s);
            return s;
        }

        public Shot Straight(Transform visual, Vector3 from, Vector3 dir, float speed, float radius,
                             float damage, float impact, float range, string label) =>
            Add(new Shot
            {
                kind = Kind.Straight, visual = visual, pos = from, vel = dir.normalized * speed, speed = speed, radius = radius,
                damage = damage, impact = impact, life = range / Mathf.Max(0.1f, speed), label = label,
            });

        public Shot Homing(Transform visual, Vector3 from, Vector3 dir, float speed, float turnDegPerSec, float radius,
                           float damage, float impact, float life, string label) =>
            Add(new Shot
            {
                kind = Kind.Homing, visual = visual, pos = from, vel = dir.normalized * speed, speed = speed, turnRate = turnDegPerSec,
                radius = radius, damage = damage, impact = impact, life = life, label = label,
            });

        /// <param name="arc">extra height at the middle of the flight (0: straight line, e.g. a drop)</param>
        public Shot Lob(Transform visual, Vector3 from, Vector3 to, float flightTime, float arc, float blastRadius,
                        float damage, float impact, string label) =>
            Add(new Shot
            {
                kind = Kind.Lob, visual = visual, pos = from, target = to, flight = Mathf.Max(0.05f, flightTime), arc = arc,
                blast = blastRadius, damage = damage, impact = impact, label = label, life = flightTime + 0.1f,
            });

        public Shot Boomerang(Transform visual, Vector3 from, Vector3 to, float speed, Func<Vector3> back, float radius,
                              float damage, float impact, string label) =>
            Add(new Shot
            {
                kind = Kind.Boomerang, visual = visual, pos = from, target = to, speed = speed, home = back, radius = radius,
                damage = damage, impact = impact, life = 8f, label = label,
            });

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            for (int i = shots.Count - 1; i >= 0; i--)
            {
                var s = shots[i];
                Vector3 prev = s.pos;
                bool alive = Step(s, dt);
                if (alive && s.kind != Kind.Lob && Sweep(s, prev, s.pos) && s.kind != Kind.Boomerang) alive = false;
                if (s.visual)
                {
                    s.visual.position = s.pos;
                    if (s.spin != 0f) s.visual.Rotate(s.spinAxis, s.spin * dt, Space.World);
                    else if (s.vel.sqrMagnitude > 1e-4f) s.visual.rotation = Quaternion.LookRotation(s.vel);
                }
                if (alive) continue;
                End(s);
                shots.RemoveAt(i);
            }
        }

        bool Step(Shot s, float dt)
        {
            float age = Time.time - s.born;
            switch (s.kind)
            {
                case Kind.Straight:
                    s.pos += s.vel * dt;
                    return age < s.life;

                case Kind.Homing:
                    if (PlayerChest(out var chest))
                    {
                        Vector3 want = (chest - s.pos).normalized * s.speed;
                        s.vel = Vector3.RotateTowards(s.vel, want, s.turnRate * Mathf.Deg2Rad * dt, 0f);
                    }
                    s.pos += s.vel * dt;
                    return age < s.life;

                case Kind.Lob:
                {
                    float u = age / s.flight;
                    TelegraphView.Danger(s.target, s.blast, Mathf.Clamp01(u));
                    if (u >= 1f)
                    {
                        s.pos = s.target;
                        Burst(s);
                        return false;
                    }
                    Vector3 p = Vector3.Lerp(s.start, s.target, u);
                    p.y += s.arc * 4f * u * (1f - u);
                    s.vel = (p - s.pos) / dt;
                    s.pos = p;
                    return true;
                }

                case Kind.Boomerang:
                {
                    Vector3 goal = s.returning && s.home != null ? s.home() : s.target;
                    Vector3 to = goal - s.pos;
                    float step = s.speed * (s.returning ? 1.15f : 1f) * dt;
                    if (to.magnitude <= step)
                    {
                        s.pos = goal;
                        if (s.returning || s.home == null) return false;   // caught
                        s.returning = true;
                        s.done.Clear();                                    // can hit again on the way back
                        return true;
                    }
                    s.vel = to.normalized * (step / dt);
                    s.pos += to.normalized * step;
                    return age < s.life;
                }
            }
            return false;
        }

        // the swept segment against every body on the other side; true if it struck one
        bool Sweep(Shot s, Vector3 a, Vector3 b)
        {
            bool struck = false;
            for (int k = Hurtboxes.All.Count - 1; k >= 0; k--)
            {
                var body = Hurtboxes.All[k];
                var hp = body.Health;
                if (!hp || hp == self || hp.IsDead || body.EnemySide || s.done.Contains(hp)) continue;
                if (!body.Test(a, b, s.radius, out var point, out var bone, out var label)) continue;
                s.done.Add(hp);   // hit or dodged: this shot is done with the body
                Vector3 dir = s.vel;
                dir.y = 0f;
                bool landed = attacker.ApplyHit(hp, new HitInfo
                {
                    damage = s.damage, impact = s.impact, point = point, bone = bone, partName = label,
                    direction = dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector3.forward,
                }, s.label);
                if (!landed) continue;
                struck = true;
                if (CombatFx.I)
                {
                    CombatFx.I.Sparks(point, -s.vel.normalized, 14, new Color(1f, 0.8f, 0.5f), 4f);
                    CombatFx.I.Flash(point, 1.2f, new Color(1.6f, 1.1f, 0.6f));
                }
            }
            return struck;
        }

        void Burst(Shot s)
        {
            Vector3 at = s.target;
            if (shock) shock.Burst(at, s.blast, false);
            else if (CombatFx.I)
            {
                CombatFx.I.Dust(at, 10, 1.2f);
                CombatFx.I.Play(ProceduralSfx.HeavyHit, 0.6f, 1.1f);
            }
            Vector3 lo = at + Vector3.up * 0.3f, hi = at + Vector3.up * 1.6f;
            for (int k = Hurtboxes.All.Count - 1; k >= 0; k--)
            {
                var body = Hurtboxes.All[k];
                var hp = body.Health;
                if (!hp || hp == self || hp.IsDead || body.EnemySide) continue;
                if (!body.Test(lo, hi, s.blast, out var point, out var bone, out var label)) continue;
                Vector3 dir = point - at;
                dir.y = 0f;
                attacker.ApplyHit(hp, new HitInfo
                {
                    damage = s.damage, impact = s.impact, point = point, bone = bone, partName = label,
                    direction = dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector3.forward,
                }, s.label);
            }
        }

        void End(Shot s)
        {
            s.onEnd?.Invoke(s);
            if (s.visual && !s.keepVisual) Destroy(s.visual.gameObject);
        }

        static PlayerController player;

        /// <summary>The player's chest, where aimed shots go.</summary>
        public static bool PlayerChest(out Vector3 chest)
        {
            if (!player) player = FindFirstObjectByType<PlayerController>();
            chest = player ? player.transform.position + Vector3.up * 1.1f : Vector3.zero;
            return player && player.CurrentState != PlayerController.State.Dead;
        }

        /// <summary>Where to aim so a shot at speed meets a target moving at vel (first order).</summary>
        public static Vector3 Lead(Vector3 from, Vector3 target, Vector3 vel, float speed, float amount = 1f)
        {
            float t = (target - from).magnitude / Mathf.Max(0.1f, speed);
            return target + vel * (t * amount);
        }
    }
}

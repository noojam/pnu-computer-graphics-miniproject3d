// Space Cut: the swordsman's skill (F, needs a full Focus gauge, filled by landing hits).
//
//   Charge   the sword is raised overhead; light gathers on the blade, colour drains from the
//            world, the camera drops low and looks up at the sky
//   Swing    one vertical cut down the line the player faces
//   Freeze   time stops for a moment: the screen splits along the cut (a seam of light, the two
//            halves sliding past each other), flash
//   Release  time resumes: the cut races forward along the plane - the ground tears open to the
//            horizon, clouds ahead are sliced in two, and every body the plane passes through
//            within range is cut (heavy damage, breaks poise)
//
// The cut is the vertical plane through the player containing its facing: on screen that plane
// meets the sky along its vanishing line, which is where the seam is drawn.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Combat
{
    [RequireComponent(typeof(PlayerController), typeof(MeleeAttacker))]
    public class SpaceCutSkill : MonoBehaviour
    {
        [Header("Focus gauge (filled by landing hits)")]
        public float maxFocus = 100f;
        public float focusPerImpact = 10f;
        public float startFocus = 100f;

        [Header("Cut")]
        public AttackData attack;
        public float range = 80f;
        public float damage = 160f;
        public float impact = 4f;
        public float crackLength = 90f;
        public float crackWidth = 1.3f;
        public float frontSpeed = 110f;      // m/s the cut travels after the freeze
        public float freezeTime = 0.6f;      // real seconds
        public float slabHalfWidth = 0.35f;  // how close to the plane a body part must be

        [Header("Links")]
        public ThirdPersonCamera cam;
        public GroundCracks cracks;
        public CloudField clouds;
        public ScreenCut screen;
        public Volume skillVolume;

        public float Focus { get; private set; }
        public bool Ready => Focus >= maxFocus;
        public bool Busy => stage != Stage.None;
        /// <summary>The player may move again (the cut may still be travelling).</summary>
        public bool PlayerFree => stage == Stage.None || (stage == Stage.Release && !attacker.Busy);

        enum Stage { None, Charge, Swing, Freeze, Release }

        Stage stage;
        MeleeAttacker attacker;
        Health self;
        float stageReal, releaseTime, volumeWant, cineWant, shiftVel;
        Vector3 origin, fwd, normal;
        readonly HashSet<Health> hit = new();

        static readonly Color Light = new(0.55f, 0.85f, 1f);

        void Awake()
        {
            attacker = GetComponent<MeleeAttacker>();
            self = GetComponent<Health>();
            Focus = startFocus;
            attacker.Landed += (h, info) =>
            {
                if (stage == Stage.None) Focus = Mathf.Min(maxFocus, Focus + focusPerImpact * info.impact);
            };
        }

        public bool TryStart()
        {
            if (Busy || !Ready || attack == null) return false;
            Focus = 0f;
            stage = Stage.Charge;
            hit.Clear();
            attacker.Begin(attack);
            volumeWant = 0.55f;
            cineWant = 1f;
            if (CombatFx.I) CombatFx.I.Play(ProceduralSfx.Charge, 0.8f, 1f);
            return true;
        }

        void Update()
        {
            float rdt = Time.unscaledDeltaTime;
            switch (stage)
            {
                case Stage.Charge:
                    if (CombatFx.I && attacker.hitboxes.Length > 0)
                    {
                        attacker.HitboxWorld(0, out var a, out var b, out _);
                        CombatFx.I.Gather(Vector3.Lerp(a, b, Random.value), 3, Light, 2.2f, 0.35f);
                    }
                    if (attacker.CurrentPhase == MeleeAttacker.Phase.Active)
                    {
                        stage = Stage.Swing;
                        if (CombatFx.I) CombatFx.I.Play(ProceduralSfx.BigWhoosh, 0.9f, 0.8f);
                    }
                    else if (!attacker.Busy) stage = Stage.None;   // interrupted
                    break;

                case Stage.Swing:
                    if (attacker.CurrentPhase != MeleeAttacker.Phase.Active) BeginFreeze();
                    break;

                case Stage.Freeze:
                    stageReal += rdt;
                    float u = Mathf.Clamp01(stageReal / freezeTime);
                    if (screen)
                    {
                        screen.flash = Mathf.MoveTowards(screen.flash, 0f, rdt * 5f);
                        screen.shift = Mathf.SmoothStep(0f, 0.016f, u);           // the halves start to slide
                        screen.glow = 1.3f + 0.25f * Mathf.Sin(stageReal * 45f);
                    }
                    if (stageReal >= freezeTime) Release();
                    break;

                case Stage.Release:
                    DamageAlongFront((Time.time - releaseTime) * frontSpeed);
                    if (Time.time - releaseTime > range / frontSpeed + 0.2f && !attacker.Busy) stage = Stage.None;
                    break;
            }

            if (skillVolume) skillVolume.weight = Mathf.MoveTowards(skillVolume.weight, volumeWant, rdt * 2.2f);
            if (cam) cam.cinematic = Mathf.MoveTowards(cam.cinematic, cineWant, rdt * (cineWant > 0f ? 2.5f : 1.2f));
            if (screen && stage != Stage.Freeze)
            {
                screen.glow = Mathf.MoveTowards(screen.glow, 0f, rdt * 2.4f);
                screen.flash = Mathf.MoveTowards(screen.flash, 0f, rdt * 4f);
                shiftVel += (-160f * screen.shift - 12f * shiftVel) * rdt;     // spring back with a little overshoot
                screen.shift += shiftVel * rdt;
                if (Mathf.Abs(screen.shift) < 1e-5f && Mathf.Abs(shiftVel) < 1e-4f) screen.shift = shiftVel = 0f;
            }
        }

        void BeginFreeze()
        {
            stage = Stage.Freeze;
            stageReal = 0f;
            origin = transform.position;
            fwd = transform.forward;
            fwd.y = 0f;
            fwd.Normalize();
            normal = Vector3.Cross(Vector3.up, fwd);

            HitStop.Freeze(freezeTime + 0.05f);
            volumeWant = 1f;
            if (screen)
            {
                screen.SetLineFromPlane(fwd, fwd + Vector3.up);   // two directions in the cut plane
                screen.glow = 1.4f;
                screen.flash = 0.9f;
                screen.shift = 0f;
                shiftVel = 0f;
            }
            if (cam) cam.Shake(0.25f);
            if (CombatFx.I)
            {
                CombatFx.I.Play(ProceduralSfx.Cut, 1f, 1f);
                attacker.HitboxWorld(0, out var a, out var b, out _);
                CombatFx.I.Flash(b, 2.5f, Light);
            }
        }

        void Release()
        {
            stage = Stage.Release;
            releaseTime = Time.time;
            if (cracks)
            {
                cracks.frontSpeed = frontSpeed;
                cracks.Open(origin + fwd * 0.8f, fwd, crackLength, crackWidth);
            }
            if (clouds) clouds.Cut(origin, fwd, normal, frontSpeed);
            volumeWant = 0f;
            cineWant = 0f;
            if (screen) screen.flash = 0.35f;
            if (cam) cam.Shake(0.9f);
            if (CombatFx.I)
            {
                CombatFx.I.Play(ProceduralSfx.Boom, 1f, 1f);
                CombatFx.I.Embers(origin + fwd * 1.5f + Vector3.up * 0.5f, 40, Light, 1.2f, 3f);
            }
        }

        // every body the plane passes through, as the cut travels forward
        void DamageAlongFront(float front)
        {
            float reach = Mathf.Min(front, range);
            foreach (var body in Hurtboxes.All)
            {
                var hp = body.Health;
                if (!hp || hp == self || hp.IsDead || hit.Contains(hp)) continue;
                float along = Vector3.Dot(body.BoundCenter - origin, fwd);
                if (along < -1f || along > reach) continue;
                for (int i = 0; i < body.capsules.Length; i++)
                {
                    body.World(i, out var a, out var b, out float r);
                    float da = Vector3.Dot(a - origin, normal), db = Vector3.Dot(b - origin, normal);
                    bool crosses = da * db <= 0f;
                    if (!crosses && Mathf.Min(Mathf.Abs(da), Mathf.Abs(db)) > r + slabHalfWidth) continue;
                    float t = crosses && Mathf.Abs(da - db) > 1e-5f ? da / (da - db) : (Mathf.Abs(da) < Mathf.Abs(db) ? 0f : 1f);
                    Vector3 point = Vector3.Lerp(a, b, t);
                    Vector3 push = normal * (da + db >= 0f ? 1f : -1f);
                    var info = new HitInfo
                    {
                        attacker = attacker, damage = damage, impact = impact, point = point,
                        direction = push, bone = body.capsules[i].bone, partName = body.capsules[i].label,
                    };
                    hit.Add(hp);
                    if (hp.TryHit(info))
                    {
                        HitLog.Add(point, false, $"SPACE CUT hit {hp.name} ({info.partName}) -{damage:0}");
                        if (CombatFx.I)
                        {
                            CombatFx.I.Sparks(point, push, 60, Light, 9f);
                            CombatFx.I.Sparks(point, -push, 30, Color.white, 6f);
                            CombatFx.I.Flash(point, 3f, Light);
                            CombatFx.I.Play(ProceduralSfx.HeavyHit, 1f, 0.8f);
                        }
                        HitStop.OnHit(1.5f);
                    }
                    break;
                }
            }
        }
    }
}

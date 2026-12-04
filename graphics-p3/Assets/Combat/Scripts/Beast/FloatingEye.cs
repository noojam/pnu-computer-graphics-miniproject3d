// One of Worrymaw's prying eyes: it pops out of the monster's body, flies over to the player and
// hovers around them at chest height, always watching. Every few seconds it swells, glints red and
// shoots a bolt at them. One cut destroys it; otherwise it bursts on its own after a while.
// It can be locked on to (Q), like the monster itself.
using UnityEngine;

namespace Combat
{
    [RequireComponent(typeof(Health))]
    public class FloatingEye : MonoBehaviour, IEnemySide
    {
        public const float Charge = 0.6f;

        Projectiles gun;
        Material boltMaterial;
        Transform ball;
        Health health;
        float born, life, angle, nextShot, chargeAt = -1f, radius, height;
        Vector3 vel;
        static PlayerController player;

        public bool Alive => this && health && !health.IsDead;

        public static FloatingEye Spawn(Projectiles gun, Vector3 from, float angle, float life, float firstShot,
                                        Material eye, Material pupil, Material bolt, int layer)
        {
            var go = new GameObject("Prying Eye") { layer = layer };
            go.transform.position = from;
            var h = go.AddComponent<Health>();
            h.maxHp = 20f;
            h.Revive();
            var e = go.AddComponent<FloatingEye>();
            e.gun = gun;
            e.boltMaterial = bolt;
            e.angle = angle;
            e.life = life;
            e.born = Time.time;
            e.nextShot = Time.time + firstShot;
            e.radius = Random.Range(3.6f, 4.6f);
            e.height = Random.Range(1.3f, 1.7f);

            e.ball = PrimitiveBody.Part("Eyeball", PrimitiveType.Sphere, go.transform, Vector3.zero, Vector3.one * 0.62f, eye);
            PrimitiveBody.Part("Pupil", PrimitiveType.Cube, e.ball, new Vector3(0f, 0f, 0.46f), new Vector3(0.14f, 0.62f, 0.1f), pupil);
            PrimitiveBody.Part("Lid", PrimitiveType.Sphere, go.transform, new Vector3(0f, 0.08f, -0.08f), new Vector3(0.7f, 0.5f, 0.64f), pupil);
            var hurt = go.AddComponent<Hurtboxes>();
            hurt.capsules = new[] { new HurtCapsule("Eye", go.transform, Vector3.zero, Vector3.zero, 0.42f) };
            hurt.boundHeight = 0f;
            hurt.boundRadius = 0.6f;
            hurt.topHeight = 0.5f;
            h.Died += e.Pop;
            var lockOn = go.AddComponent<LockOnTarget>();   // aim point: the eye itself
            lockOn.point = go.transform;
            if (CombatFx.I)
            {
                CombatFx.I.Flash(from, 1.4f, new Color(1.6f, 1.2f, 0.3f));
                CombatFx.I.Play(ProceduralSfx.Whoosh, 0.5f, 1.6f);
            }
            return e;
        }

        void Awake() => health = GetComponent<Health>();

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f || health.IsDead) return;
            if (!player) player = FindFirstObjectByType<PlayerController>();
            if (!player || Time.time - born > life || player.CurrentState == PlayerController.State.Dead) { Pop(); return; }

            // drift round the player, bobbing, smoothly (a little lag reads as floating)
            angle += 22f * dt;
            Vector3 p = player.transform.position;
            Vector3 slot = p + Quaternion.Euler(0f, angle, 0f) * Vector3.forward * radius
                         + Vector3.up * (height + 0.25f * Mathf.Sin((Time.time - born) * 2.3f + angle));
            transform.position = Vector3.SmoothDamp(transform.position, slot, ref vel, 0.55f, 9f, dt);
            Vector3 chest = p + Vector3.up * 1.1f;
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(chest - transform.position), 1f - Mathf.Exp(-10f * dt));

            // swell and glint, then shoot
            if (chargeAt < 0f && Time.time >= nextShot)
            {
                chargeAt = Time.time;
                if (CombatFx.I) CombatFx.I.Flash(transform.position + transform.forward * 0.3f, 1.1f, new Color(2.2f, 0.4f, 0.2f));
            }
            float c = chargeAt < 0f ? 0f : Mathf.Clamp01((Time.time - chargeAt) / Charge);
            ball.localScale = Vector3.one * (0.62f * (1f + 0.45f * c));
            if (c >= 1f)
            {
                chargeAt = -1f;
                nextShot = Time.time + Random.Range(2.0f, 2.8f);
                Vector3 from = transform.position + transform.forward * 0.4f;
                var bolt = Projectiles.Visual(PrimitiveType.Sphere, boltMaterial, Vector3.one * 0.3f, gameObject.layer);
                gun.Straight(bolt, from, chest - from, 13f, 0.2f, 12f, 0.8f, 22f, "prying eye bolt");
                if (CombatFx.I) CombatFx.I.Play(ProceduralSfx.Whoosh, 0.35f, 1.8f);
            }
        }

        public void Pop()
        {
            if (!this) return;
            if (CombatFx.I)
            {
                CombatFx.I.Sparks(transform.position, Vector3.up, 18, new Color(1.6f, 1.2f, 0.3f), 4f);
                CombatFx.I.Flash(transform.position, 1.2f, new Color(1.6f, 1.2f, 0.3f));
                CombatFx.I.Play(ProceduralSfx.Hit, 0.5f, 1.5f);
            }
            Destroy(gameObject);
        }
    }
}

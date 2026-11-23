// Test target: takes hits, falls when its HP runs out and stands up again after a few seconds.
// With `attacks` on it also swings an overhead slam at the player when the player is close,
// which is what the roll i-frames are tested against until the real enemy AI exists.
using UnityEngine;

namespace Combat
{
    [RequireComponent(typeof(Health))]
    public class TrainingDummy : MonoBehaviour
    {
        public float respawnDelay = 3f;

        [Header("Attacking")]
        public bool attacks;
        public AttackData attack;
        public float attackRange = 2.0f;   // the slam reaches about 1.8 m ahead plus a short lunge
        public float attackInterval = 2.5f;
        public float turnSpeed = 240f;

        Health health;
        MeleeAttacker attacker;
        LockOnTarget target;
        Transform player;
        float deadFor, cooldown = 1.5f;

        void Awake()
        {
            health = GetComponent<Health>();
            attacker = GetComponent<MeleeAttacker>();
            target = GetComponent<LockOnTarget>();
            health.Died += () =>
            {
                if (attacker) attacker.Cancel();
                if (target) target.targetable = false;
                deadFor = 0f;
            };
            health.Revived += () => { if (target) target.targetable = true; };
        }

        void Start()
        {
            var p = FindFirstObjectByType<PlayerController>();
            if (p) player = p.transform;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (health.IsDead)
            {
                if ((deadFor += dt) >= respawnDelay) health.Revive();
                return;
            }
            if (!attacks || attacker == null || attack == null || player == null) return;

            Vector3 to = player.position - transform.position;
            to.y = 0f;
            // step forward with the swing, but never into the player (no CharacterController here)
            float lunge = Mathf.Min(attacker.Tick(dt), Mathf.Max(0f, to.magnitude - 1.0f));
            transform.position += transform.forward * lunge;
            bool windup = attacker.CurrentPhase == MeleeAttacker.Phase.Windup;
            if (attacker.Busy && !windup) return;            // committed once the swing starts

            if (to.magnitude <= attackRange + 1.5f && to.sqrMagnitude > 1e-4f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(to), turnSpeed * dt);
            if (attacker.Busy) return;

            cooldown -= dt;
            if (cooldown <= 0f && to.magnitude <= attackRange && Vector3.Angle(transform.forward, to) < 25f)
            {
                attacker.Begin(attack);
                cooldown = attackInterval;
            }
        }
    }
}

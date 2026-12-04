// Hit points. Every hit goes through TryHit, which refuses it while the owner is invulnerable
// (roll i-frames) and reports that as a dodge instead.
using System;
using UnityEngine;

namespace Combat
{
    public class Health : MonoBehaviour
    {
        public float maxHp = 100f;

        public float Hp { get; private set; }
        public bool IsDead => Hp <= 0f;
        public float LastHitTime { get; private set; } = -99f;

        /// <summary>Asked on every hit; true = ignore it (i-frames). Set by the owner.</summary>
        public Func<bool> invulnerable;

        public event Action<HitInfo> Hit;
        public event Action<HitInfo> Dodged;
        public event Action Died;
        public event Action Revived;

        void Awake() => Hp = maxHp;

        /// <returns>true if the hit landed</returns>
        public bool TryHit(in HitInfo hit)
        {
            if (IsDead) return false;
            if (invulnerable != null && invulnerable())
            {
                Dodged?.Invoke(hit);
                return false;
            }
            Hp = Mathf.Max(0f, Hp - hit.damage);
            LastHitTime = Time.time;
            Hit?.Invoke(hit);
            if (IsDead) Died?.Invoke();
            return true;
        }

        /// <summary>Dies at once, whatever the i-frames (falling off the world).</summary>
        public void Kill()
        {
            if (IsDead) return;
            Hp = 0f;
            LastHitTime = Time.time;
            Died?.Invoke();
        }

        public void Revive()
        {
            Hp = maxHp;
            Revived?.Invoke();
        }
    }
}

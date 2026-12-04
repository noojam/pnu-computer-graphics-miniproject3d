// One walled boss room with a fog gate in the wall that faces the hub.
//
//   Sealed   ──previous boss down──>  Open  ──E at the gate: walk through──>  Fighting
//   Fighting ──boss HP 0──> Cleared (the fog fades and the doorway stays open for good)
//   Fighting ──player died──> Open (the boss is put back at full HP, asleep on its spawn point)
//
// The fog blocks the doorway with a collider in every state but Cleared; BossProgress turns it off
// for the moment the player walks through. A room without a boss (not built yet) stays Sealed and
// is skipped by the progression.
using System;
using UnityEngine;

namespace Combat
{
    public class BossRoom : MonoBehaviour
    {
        public enum State { Sealed, Open, Fighting, Cleared }

        public string title = "Boss Room";
        [Tooltip("The boss inside; empty = room not built yet")]
        public AI.EnemyBrain boss;
        [Tooltip("Doorway centre on the ground, forward pointing into the room")]
        public Transform gate;
        public Renderer fog;
        public Collider gateBlock;
        public float radius = 18f;
        [ColorUsage(false, true)] public Color openColor = new(1.6f, 1.5f, 1.3f, 1f);
        [ColorUsage(false, true)] public Color sealedColor = new(1.3f, 0.12f, 0.08f, 1f);
        public float fogAlpha = 0.85f;

        public State Current { get; private set; } = State.Sealed;
        public bool HasBoss => boss;
        public event Action<BossRoom> Cleared;

        Material fogMat;
        Color colour;
        float alpha, clearedAt = -1f;

        void Awake()
        {
            if (fog) fogMat = fog.material;   // own instance: each gate fades on its own
            colour = sealedColor;
            alpha = fogAlpha;
        }

        void Start()
        {
            if (!boss) return;
            boss.dormant = true;      // waits on its spawn point until the fight starts
            boss.respawns = false;    // a felled boss stays down
            boss.Health.Died += OnBossDied;
        }

        /// <summary>Player within this room's walls (flat distance from the centre).</summary>
        public bool Contains(Vector3 p)
        {
            Vector3 d = p - transform.position;
            d.y = 0f;
            return d.magnitude < radius;
        }

        public void Open()
        {
            if (Current == State.Sealed && HasBoss) Current = State.Open;
        }

        /// <summary>The player starts walking through: the fog lets them pass.</summary>
        public void BeginPassage()
        {
            if (gateBlock) gateBlock.enabled = false;
        }

        /// <summary>The player is inside: the fog closes behind them and the boss wakes.</summary>
        public void EndPassage()
        {
            if (Current == State.Cleared) return;
            if (gateBlock) gateBlock.enabled = true;
            Current = State.Fighting;
            if (boss.Health.Hp < boss.Health.maxHp) boss.ResetFight();   // every attempt starts at full HP
            boss.Wake();
        }

        /// <summary>The player died during the fight: everything back as it was before entering.</summary>
        public void ResetAfterDeath()
        {
            if (Current != State.Fighting) return;
            boss.ResetFight();
            Current = State.Open;
        }

        void OnBossDied()
        {
            if (Current == State.Cleared) return;
            Current = State.Cleared;
            clearedAt = Time.time;
            Cleared?.Invoke(this);
        }

        void Update()
        {
            // fog: red while sealed, pale while passable, fades away a moment after the boss falls
            bool gone = Current == State.Cleared && Time.time - clearedAt > 2.5f;
            Color wantColour = Current == State.Sealed ? sealedColor : openColor;
            float wantAlpha = gone ? 0f : fogAlpha;
            float k = 1f - Mathf.Exp(-3f * Time.deltaTime);
            colour = Color.Lerp(colour, wantColour, k);
            alpha = Mathf.MoveTowards(alpha, wantAlpha, Time.deltaTime * (gone ? 0.5f : 2f));
            if (fogMat)
            {
                fogMat.SetColor("_Color", colour);
                fogMat.SetFloat("_Alpha", alpha);
            }
            if (fog) fog.enabled = alpha > 0.005f;
            if (gone && gateBlock && gateBlock.enabled) gateBlock.enabled = false;
        }
    }
}

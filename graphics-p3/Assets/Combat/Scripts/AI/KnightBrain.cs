// The Knight: a humanoid sword fighter.
//
// Behaviour tree (priority from top to bottom):
//   Engage
//   ├ Punish     player swings within 2.6 m        -> jab                    (cooldown 6 s)
//   ├ Charge     player farther than 7 m           -> run in + lunge slash   (cooldown 8-10 s)
//   ├ Approach   player out of reach (> 3.2 m)     -> walk in to 2.4 m
//   ├ Pacing     (cooldown 1.6-2.8 s between close attacks)
//   │  └ Pick    weighted: 3-hit combo 3, delayed slam 2, backstep 1
//   └ Circle     strafe around the player for 1.2-2.4 s
using UnityEngine;

namespace Combat.AI
{
    public class KnightBrain : EnemyBrain
    {
        [Header("Attacks")]
        public AttackData[] combo = System.Array.Empty<AttackData>();
        public AttackData delayedSlam;
        public AttackData lungeSlash;
        public AttackData quickJab;

        protected override Node<EnemyBrain> BuildTree()
        {
            return new Selector<EnemyBrain>("Engage",
                new Sequence<EnemyBrain>("Punish",
                    new Condition<EnemyBrain>("player swings close", b => b.PlayerAttacking && b.Dist < 2.6f),
                    new Cooldown<EnemyBrain>("cd", 6f, 6f, new AttackChain("Jab", () => new[] { quickJab }))),
                new Sequence<EnemyBrain>("Charge",
                    new Condition<EnemyBrain>("far > 7m", b => b.Dist > 7f),
                    new Cooldown<EnemyBrain>("cd", 8f, 10f,
                        new Sequence<EnemyBrain>("Run in + slash",
                            new ChargeIn("Charge", 3.4f, 2.5f),
                            new AttackChain("Lunge slash", () => new[] { lungeSlash })))),
                new Sequence<EnemyBrain>("Approach",
                    new Condition<EnemyBrain>("out of reach > 3.2m", b => b.Dist > 3.2f),
                    new MoveTo("Walk in", 2.4f, 4f)),
                new Cooldown<EnemyBrain>("Pacing", 1.6f, 2.8f,
                    new WeightedRandom<EnemyBrain>("Pick",
                        (3f, new AttackChain("3-hit combo", () => combo)),
                        (2f, new AttackChain("Delayed slam", () => new[] { delayedSlam })),
                        (1f, new Backstep("Backstep", 2.6f, 0.45f)))),
                new Strafe("Circle", 1.2f, 2.4f, 2.8f));
        }
    }
}

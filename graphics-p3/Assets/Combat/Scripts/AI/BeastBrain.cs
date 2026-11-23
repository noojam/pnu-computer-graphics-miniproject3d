// The monster: a four-legged beast with more varied, slower and very readable patterns.
//
// Behaviour tree (priority from top to bottom):
//   Engage
//   ├ Opening roar      first time it sees the player
//   ├ Enrage roar       once, when HP drops under 50 % (then: shorter pacing, 3-hit claw combo)
//   ├ Behind            player behind it within 5.5 m      -> tail sweep (spin)    (cooldown 4-5 s)
//   ├ Charge            player farther than 11 m           -> straight rush        (cooldown 9-12 s)
//   ├ Leap              player 6-14 m away                 -> leap slam on them    (cooldown 7-10 s)
//   ├ Approach          player out of reach (> 4.6 m)      -> prowl in to 3.4 m
//   ├ Pacing            (cooldown 2-3.4 s between close attacks; x0.7 when enraged)
//   │  └ Pick           weighted: claw combo 3, bite 2, ground pound 2, tail sweep 1
//   └ Prowl             circle at 4.2 m for 1.5-3 s
using UnityEngine;

namespace Combat.AI
{
    public class BeastBrain : EnemyBrain
    {
        [Header("Attacks")]
        public BeastAttackData swipeR, swipeL, crush, bite, groundPound, tailSweep, leapSlam, charge, roar;

        [Header("Phases")]
        [Range(0f, 1f)] public float enrageAt = 0.5f;
        public float enragedPacing = 0.7f;

        public bool Enraged => Health && Health.Hp < Health.maxHp * enrageAt;

        bool roared, enrageRoared;
        Cooldown<EnemyBrain> pacing;

        protected override Node<EnemyBrain> BuildTree()
        {
            pacing = new Cooldown<EnemyBrain>("Pacing", 2.0f, 3.4f,
                new WeightedRandom<EnemyBrain>("Pick",
                    (3f, new AttackChain("Claw combo", () => Enraged ? new AttackData[] { swipeR, swipeL, crush } : new AttackData[] { swipeR, swipeL })),
                    (2f, new AttackChain("Bite", () => new AttackData[] { bite })),
                    (2f, new AttackChain("Ground pound", () => new AttackData[] { groundPound })),
                    (1f, new AttackChain("Tail sweep", () => new AttackData[] { tailSweep }))));

            return new Selector<EnemyBrain>("Engage",
                new Sequence<EnemyBrain>("Opening roar",
                    new Condition<EnemyBrain>("first sight", b => !roared),
                    new Do<EnemyBrain>("mark", b => roared = true),
                    new AttackChain("Roar", () => new AttackData[] { roar })),
                new Sequence<EnemyBrain>("Enrage roar",
                    new Condition<EnemyBrain>("HP < 50%", b => Enraged && !enrageRoared),
                    new Do<EnemyBrain>("mark", b => enrageRoared = true),
                    new AttackChain("Roar", () => new AttackData[] { roar })),
                new Sequence<EnemyBrain>("Behind",
                    new Condition<EnemyBrain>("player behind < 5.5m", b => b.AngleToPlayer > 110f && b.Dist < 5.5f),
                    new Cooldown<EnemyBrain>("cd", 4f, 5f, new AttackChain("Tail sweep", () => new AttackData[] { tailSweep }))),
                new Sequence<EnemyBrain>("Charge",
                    new Condition<EnemyBrain>("far > 11m", b => b.Dist > 11f),
                    new Cooldown<EnemyBrain>("cd", 9f, 12f, new AttackChain("Charge", () => new AttackData[] { charge }))),
                new Sequence<EnemyBrain>("Leap",
                    new Condition<EnemyBrain>("6-14m", b => b.Dist > 6f && b.Dist < 14f),
                    new Cooldown<EnemyBrain>("cd", 7f, 10f,
                        new AttackChain("Leap slam", () => new AttackData[] { leapSlam },
                                        aimLanding: true, landShort: BeastBody.ShockwaveCentre.z, minLeap: 3f, maxLeap: 11f))),
                new Sequence<EnemyBrain>("Approach",
                    new Condition<EnemyBrain>("out of reach > 4.6m", b => b.Dist > 4.6f),
                    new MoveTo("Prowl in", 3.4f, 5f)),
                pacing,
                new Strafe("Prowl", 1.5f, 3f, 4.2f));
        }

        protected override void Update()
        {
            if (pacing != null) pacing.scale = Enraged ? enragedPacing : 1f;
            base.Update();
        }

        protected override void OnRespawned()
        {
            roared = false;
            enrageRoared = false;
        }
    }
}

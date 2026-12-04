// Keeps the Mirror Self's body physics the same as the player's: every frame it copies the player's
// active ragdoll and physical legs settings (floppiness, stiffness, damping, lag, leg strength, step
// timing, fatigue... and whether they are on at all). A floppy player fights a floppy reflection, and
// a tired player a tired one. Also used on its clones.
using UnityEngine;

namespace Combat
{
    public class MirrorBodySync : MonoBehaviour
    {
        ActiveRagdoll mine, theirs;
        PhysicalLegs myLegs, theirLegs;

        void Start()
        {
            mine = GetComponent<ActiveRagdoll>();
            myLegs = GetComponent<PhysicalLegs>();
            var player = FindFirstObjectByType<PlayerController>();
            if (!player) return;
            theirs = player.GetComponent<ActiveRagdoll>();
            theirLegs = player.GetComponent<PhysicalLegs>();
            Sync();
        }

        void Update() => Sync();

        void Sync()
        {
            if (mine && theirs)
            {
                if (mine.simulate != theirs.simulate)
                {
                    mine.simulate = theirs.simulate;
                    mine.Clear();
                }
                mine.floppiness = theirs.floppiness;
                mine.baseStiffness = theirs.baseStiffness;
                mine.damping = theirs.damping;
                mine.inertia = theirs.inertia;
                mine.animationLag = theirs.animationLag;
                mine.maxAngle = theirs.maxAngle;
                mine.hitStrength = theirs.hitStrength;
                mine.chainFalloff = theirs.chainFalloff;
                mine.fatigue = theirs.fatigue;   // as tired as the player
                mine.fatigueEffect = theirs.fatigueEffect;
            }
            if (myLegs && theirLegs)
            {
                myLegs.simulate = theirLegs.simulate;
                myLegs.legStrength = theirLegs.legStrength;
                myLegs.tiredStrength = theirLegs.tiredStrength;
                myLegs.stepTime = theirLegs.stepTime;
                myLegs.stepTrigger = theirLegs.stepTrigger;
                myLegs.maxStride = theirLegs.maxStride;
                myLegs.stepHeight = theirLegs.stepHeight;
                myLegs.captureLead = theirLegs.captureLead;
                myLegs.weightShift = theirLegs.weightShift;
                myLegs.swayInertia = theirLegs.swayInertia;
                myLegs.landingDip = theirLegs.landingDip;
                myLegs.maxOffset = theirLegs.maxOffset;
            }
        }
    }
}

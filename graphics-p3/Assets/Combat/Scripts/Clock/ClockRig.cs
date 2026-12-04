// The Deadline Clock's movable parts, for the animator (filled in by ClockBody.Build).
using UnityEngine;

namespace Combat
{
    public class ClockRig : MonoBehaviour
    {
        public Transform body, minuteHand, hourHand, secondHand, hammer, bellL, bellR, legL, legR;
        public Renderer face;
        public Renderer[] marks;
        [HideInInspector] public Vector3 bodyRest;
    }
}

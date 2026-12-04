// Turns an object steadily about its own forward axis (the clock tower's wall gears).
using UnityEngine;

namespace Combat
{
    public class Spinner : MonoBehaviour
    {
        [Tooltip("Degrees per second about the local forward axis (+ = counter-clockwise seen from the front)")]
        public float speed = 12f;
        [Tooltip("Turn in steps, like a clock's escapement (0 = smoothly)")]
        public float tickEvery;

        float acc;

        void Update()
        {
            if (tickEvery <= 0f) { transform.Rotate(0f, 0f, speed * Time.deltaTime, Space.Self); return; }
            acc += Time.deltaTime;
            if (acc < tickEvery) return;
            acc -= tickEvery;
            transform.Rotate(0f, 0f, speed * tickEvery, Space.Self);
        }
    }
}

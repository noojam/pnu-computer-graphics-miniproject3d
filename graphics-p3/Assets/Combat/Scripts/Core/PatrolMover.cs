// Test dummy movement: walk back and forth between two points, pausing at each end.
// Gives the lock-on camera a moving target until the enemy AI exists.
using UnityEngine;

namespace Combat
{
    public class PatrolMover : MonoBehaviour
    {
        public Vector3 pointA, pointB;
        public float speed = 1.6f;
        public float pause = 1.2f;
        public float turnSpeed = 360f;

        bool toB = true;
        float waited;
        Health health;

        void Awake() => health = GetComponent<Health>();

        void Update()
        {
            if (health && health.IsDead) return;
            Vector3 goal = toB ? pointB : pointA;
            Vector3 to = goal - transform.position;
            to.y = 0f;
            if (to.magnitude < 0.05f)
            {
                if ((waited += Time.deltaTime) >= pause) { toB = !toB; waited = 0f; }
                return;
            }
            transform.position = Vector3.MoveTowards(transform.position, new Vector3(goal.x, transform.position.y, goal.z), speed * Time.deltaTime);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(to), turnSpeed * Time.deltaTime);
        }
    }
}

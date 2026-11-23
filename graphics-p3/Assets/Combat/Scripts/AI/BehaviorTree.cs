// A small behaviour tree, generic over the context it drives (T = the enemy brain here).
//
// Every node returns Success, Failure or Running when ticked. Composites keep "memory": a child
// that returned Running is ticked again directly next frame (an attack, once started, plays out),
// and is aborted cleanly when the owner leaves the state the tree belongs to.
//
//   Selector        try children in priority order; first one that does not fail wins
//   Sequence        run children in order; stop at the first failure
//   WeightedRandom  pick one child by weight when it starts, run it to the end
//   Condition       Success / Failure from a test
//   Cooldown        fails while cooling down; the cooldown starts when its child succeeds
//   Act             leaf action with Enter / Update / Exit
using System;
using System.Text;
using UnityEngine;

namespace Combat.AI
{
    public enum Status { Success, Failure, Running }

    public abstract class Node<T>
    {
        public readonly string name;
        public Status LastStatus { get; private set; } = Status.Failure;

        protected Node(string name) => this.name = name;

        public Status Tick(T ctx, float dt) => LastStatus = OnTick(ctx, dt);
        protected abstract Status OnTick(T ctx, float dt);

        /// <summary>Stop whatever is running below this node.</summary>
        public virtual void Abort(T ctx) => LastStatus = Status.Failure;

        /// <summary>The child that was ticked last (for the debug path).</summary>
        public virtual Node<T> Active => null;
        /// <summary>Extra state shown in the debug path, e.g. "2/3 Windup".</summary>
        public virtual string Info => null;

        /// <summary>"Engage > Close > Pick > 3-hit combo (2/3 Windup)"</summary>
        public static string Path(Node<T> root)
        {
            var sb = new StringBuilder();
            for (var n = root; n != null; n = n.Active)
            {
                if (sb.Length > 0) sb.Append(" > ");
                sb.Append(n.name);
                if (n.Info != null) sb.Append(" (").Append(n.Info).Append(')');
            }
            return sb.ToString();
        }
    }

    public abstract class Composite<T> : Node<T>
    {
        protected readonly Node<T>[] children;
        protected int running = -1;   // child to resume next tick
        protected int last = -1;      // child ticked last

        protected Composite(string name, Node<T>[] children) : base(name) => this.children = children;

        public override Node<T> Active => last >= 0 ? children[last] : null;

        public override void Abort(T ctx)
        {
            if (running >= 0) children[running].Abort(ctx);
            running = -1;
            base.Abort(ctx);
        }
    }

    public sealed class Selector<T> : Composite<T>
    {
        public Selector(string name, params Node<T>[] children) : base(name, children) { }

        protected override Status OnTick(T ctx, float dt)
        {
            for (int i = running >= 0 ? running : 0; i < children.Length; i++)
            {
                last = i;
                var s = children[i].Tick(ctx, dt);
                if (s == Status.Running) { running = i; return s; }
                if (s == Status.Success) { running = -1; return s; }
            }
            running = -1;
            return Status.Failure;
        }
    }

    public sealed class Sequence<T> : Composite<T>
    {
        public Sequence(string name, params Node<T>[] children) : base(name, children) { }

        protected override Status OnTick(T ctx, float dt)
        {
            for (int i = running >= 0 ? running : 0; i < children.Length; i++)
            {
                last = i;
                var s = children[i].Tick(ctx, dt);
                if (s == Status.Running) { running = i; return s; }
                if (s == Status.Failure) { running = -1; return s; }
            }
            running = -1;
            return Status.Success;
        }
    }

    public sealed class WeightedRandom<T> : Composite<T>
    {
        readonly float[] weights;

        public WeightedRandom(string name, params (float weight, Node<T> node)[] options)
            : base(name, Array.ConvertAll(options, o => o.node))
            => weights = Array.ConvertAll(options, o => o.weight);

        protected override Status OnTick(T ctx, float dt)
        {
            if (running < 0) running = Pick();
            last = running;
            var s = children[running].Tick(ctx, dt);
            if (s != Status.Running) running = -1;
            return s;
        }

        int Pick()
        {
            float total = 0f;
            foreach (var w in weights) total += w;
            float r = UnityEngine.Random.value * total;
            for (int i = 0; i < weights.Length; i++)
            {
                if (r < weights[i]) return i;
                r -= weights[i];
            }
            return weights.Length - 1;
        }
    }

    public sealed class Condition<T> : Node<T>
    {
        readonly Func<T, bool> test;
        public Condition(string name, Func<T, bool> test) : base(name) => this.test = test;
        protected override Status OnTick(T ctx, float dt) => test(ctx) ? Status.Success : Status.Failure;
    }

    /// <summary>Instant action: runs a callback and succeeds.</summary>
    public sealed class Do<T> : Node<T>
    {
        readonly Action<T> action;
        public Do(string name, Action<T> action) : base(name) => this.action = action;
        protected override Status OnTick(T ctx, float dt) { action(ctx); return Status.Success; }
    }

    public sealed class Cooldown<T> : Node<T>
    {
        readonly Node<T> child;
        readonly float min, max;
        float readyAt;
        bool childRunning;

        /// <summary>Multiplies the cooldown (e.g. 0.7 when the boss is enraged).</summary>
        public float scale = 1f;

        public Cooldown(string name, float min, float max, Node<T> child) : base(name)
        {
            this.child = child; this.min = min; this.max = max;
        }

        public float Remaining => Mathf.Max(0f, readyAt - Time.time);
        public override Node<T> Active => childRunning || Remaining <= 0f ? child : null;
        public override string Info => !childRunning && Remaining > 0f ? $"{Remaining:0.0}s" : null;

        protected override Status OnTick(T ctx, float dt)
        {
            if (!childRunning && Time.time < readyAt) return Status.Failure;
            var s = child.Tick(ctx, dt);
            childRunning = s == Status.Running;
            if (s == Status.Success) readyAt = Time.time + UnityEngine.Random.Range(min, max) * scale;
            return s;
        }

        public override void Abort(T ctx)
        {
            if (childRunning)
            {
                child.Abort(ctx);
                readyAt = Time.time + min;   // an interrupted move still counts as used
            }
            childRunning = false;
            base.Abort(ctx);
        }
    }

    public abstract class Act<T> : Node<T>
    {
        bool running;

        protected Act(string name) : base(name) { }

        protected override Status OnTick(T ctx, float dt)
        {
            if (!running) { running = true; Enter(ctx); }
            var s = Update(ctx, dt);
            if (s != Status.Running) { running = false; Exit(ctx); }
            return s;
        }

        public override void Abort(T ctx)
        {
            if (running) { running = false; Exit(ctx); }
            base.Abort(ctx);
        }

        protected virtual void Enter(T ctx) { }
        protected abstract Status Update(T ctx, float dt);
        protected virtual void Exit(T ctx) { }
    }
}

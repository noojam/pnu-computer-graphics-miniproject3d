// Recent hit / dodge events, read by the debug view (markers) and the HUD (event text).
using System.Collections.Generic;
using UnityEngine;

namespace Combat
{
    public struct HitEvent
    {
        public Vector3 point;
        public float time;
        public bool dodged;
        public string text;
    }

    public static class HitLog
    {
        const int MAX = 64;
        public static readonly List<HitEvent> Recent = new();

        public static void Add(Vector3 point, bool dodged, string text)
        {
            Recent.Add(new HitEvent { point = point, time = Time.time, dodged = dodged, text = text });
            if (Recent.Count > MAX) Recent.RemoveAt(0);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnPlay() => Recent.Clear();
    }
}

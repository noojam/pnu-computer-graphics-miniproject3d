// Sound effects synthesised at start-up (no audio files): filtered noise bursts, sine thumps and
// sweeps, shaped by envelopes. Cheap, but enough to give hits weight.
using System;
using UnityEngine;

namespace Combat
{
    public static class ProceduralSfx
    {
        const int Rate = 44100;
        public static AudioClip Hit, HeavyHit, Whoosh, BigWhoosh, Dodge, Charge, Cut, Boom, Step;

        public static void Init()
        {
            if (Hit) return;
            var rnd = new System.Random(5);
            float N() => (float)rnd.NextDouble() * 2f - 1f;

            // a sword biting: noise crack + mid thump
            Hit = Make("Hit", 0.22f, (t, s) =>
                LowPass(ref s.lp, N() * Mathf.Exp(-t * 38f), 0.35f) * 0.9f
                + Mathf.Sin(2f * Mathf.PI * 110f * t) * Mathf.Exp(-t * 22f) * 0.8f);
            HeavyHit = Make("HeavyHit", 0.45f, (t, s) =>
                LowPass(ref s.lp, N() * Mathf.Exp(-t * 18f), 0.22f) * 1.0f
                + Mathf.Sin(2f * Mathf.PI * (70f - 30f * t) * t) * Mathf.Exp(-t * 9f) * 1.0f);
            // a foot landing on grass: soft low thud with a little scuff
            Step = Make("Step", 0.12f, (t, s) =>
                LowPass(ref s.lp, N() * Mathf.Exp(-t * 45f), 0.12f) * 1.2f
                + Mathf.Sin(2f * Mathf.PI * 75f * t) * Mathf.Exp(-t * 35f) * 0.5f);
            // air: band-limited noise rising and falling
            Whoosh = Make("Whoosh", 0.28f, (t, s) =>
                BandNoise(ref s, N(), 0.08f + 0.25f * t / 0.28f) * Mathf.Sin(Mathf.PI * t / 0.28f) * 0.55f);
            BigWhoosh = Make("BigWhoosh", 0.45f, (t, s) =>
                BandNoise(ref s, N(), 0.05f + 0.2f * t / 0.45f) * Mathf.Sin(Mathf.PI * t / 0.45f) * 0.8f);
            Dodge = Make("Dodge", 0.2f, (t, s) =>
                BandNoise(ref s, N(), 0.3f) * Mathf.Sin(Mathf.PI * t / 0.2f) * 0.25f
                + Mathf.Sin(2f * Mathf.PI * 1200f * t) * Mathf.Exp(-t * 30f) * 0.15f);
            // skill: rising hum while charging
            Charge = Make("Charge", 0.8f, (t, s) =>
            {
                float f = 120f + 380f * t * t;
                s.phase += 2f * Mathf.PI * f / Rate;
                return (Mathf.Sin(s.phase) * 0.35f + Mathf.Sin(s.phase * 2.01f) * 0.15f + BandNoise(ref s, N(), 0.4f) * 0.1f) * Mathf.Min(1f, t * 3f);
            });
            // skill: the slice itself, a thin bright ring
            Cut = Make("Cut", 1.0f, (t, s) =>
                Mathf.Sin(2f * Mathf.PI * 3200f * t) * Mathf.Exp(-t * 5f) * 0.25f
                + Mathf.Sin(2f * Mathf.PI * 4810f * t) * Mathf.Exp(-t * 7f) * 0.15f
                + HighPass(ref s.lp, N() * Mathf.Exp(-t * 25f), 0.1f) * 0.5f);
            // skill: the world splitting, long rumble
            Boom = Make("Boom", 2.4f, (t, s) =>
                LowPass(ref s.lp, N(), 0.03f + 0.05f * Mathf.Exp(-t * 2f)) * 3.5f * Mathf.Exp(-t * 1.6f)
                + Mathf.Sin(2f * Mathf.PI * (48f - 12f * t) * t) * Mathf.Exp(-t * 1.8f) * 0.9f);
        }

        class State { public float lp, lp2, phase; }

        static AudioClip Make(string name, float seconds, Func<float, State, float> f)
        {
            int n = Mathf.CeilToInt(seconds * Rate);
            var data = new float[n];
            var s = new State();
            float peak = 1e-4f;
            for (int i = 0; i < n; i++)
            {
                data[i] = f(i / (float)Rate, s);
                peak = Mathf.Max(peak, Mathf.Abs(data[i]));
            }
            float gain = Mathf.Min(1f, 0.9f / peak);
            for (int i = 0; i < n; i++)
            {
                float fade = Mathf.Clamp01((n - i) / (Rate * 0.01f));   // no click at the end
                data[i] *= gain * fade;
            }
            var clip = AudioClip.Create(name, n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        static float LowPass(ref float y, float x, float a) => y += a * (x - y);
        static float HighPass(ref float y, float x, float a) { y += a * (x - y); return x - y; }
        static float BandNoise(ref State s, float x, float a)
        {
            s.lp += a * (x - s.lp);
            s.lp2 += a * 0.5f * (s.lp - s.lp2);
            return (s.lp - s.lp2) * 3f;
        }
    }
}

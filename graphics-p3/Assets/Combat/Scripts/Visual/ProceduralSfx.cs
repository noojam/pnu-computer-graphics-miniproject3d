// Sound effects synthesised at start-up (no audio files): filtered noise bursts, sine thumps and
// sweeps, shaped by envelopes. Cheap, but enough to give hits weight.
using System;
using UnityEngine;

namespace Combat
{
    public static class ProceduralSfx
    {
        const int Rate = 44100;
        public static AudioClip Hit, HeavyHit, Whoosh, BigWhoosh, Dodge, Charge, Cut, Boom, Step, Tick, Bell;
        /// <summary>A few different footsteps on grass, picked at random so walking doesn't repeat.</summary>
        public static AudioClip[] Steps = Array.Empty<AudioClip>();
        public static AudioClip RandomStep => Steps.Length > 0 ? Steps[UnityEngine.Random.Range(0, Steps.Length)] : Step;

        public static void Init()
        {
            if (Hit) return;
            var rnd = new System.Random(5);
            float N() => (float)rnd.NextDouble() * 2f - 1f;

            // a blow landing on a body ("thwack"): a dull punch, not a slice. A falling-pitch thump
            // (body), a short dark noise burst (impact), and a tiny click at the very start (contact)
            Hit = Make("Hit", 0.2f, (t, s) =>
                Thump(ref s, t, 170f, 55f, 0.07f) * Mathf.Exp(-t * 26f) * 1.0f
                + LowPass(ref s.lp, N() * Mathf.Exp(-t * 70f), 0.07f) * 2.2f
                + N() * Mathf.Exp(-t * 900f) * 0.25f);
            HeavyHit = Make("HeavyHit", 0.38f, (t, s) =>
                Thump(ref s, t, 130f, 38f, 0.12f) * Mathf.Exp(-t * 13f) * 1.0f
                + LowPass(ref s.lp, N() * Mathf.Exp(-t * 40f), 0.05f) * 2.6f
                + N() * Mathf.Exp(-t * 700f) * 0.25f);
            // a footstep, soft and light: heel then toe, each a gentle low knock (the shoe meeting the
            // ground) blended into muffled noise. The knock is kept faint and the attacks slow (~7 ms)
            // so it reads as a step without clomping; damped fast so it never rings like metal.
            var steps = new AudioClip[4];
            for (int v = 0; v < steps.Length; v++)
            {
                float heelHz = 118f + 8f * v, toeHz = 96f + 7f * v, toeAt = 0.07f + 0.01f * v;
                steps[v] = Make("Step " + v, 0.24f, (t, s) =>
                {
                    float heelEnv = Mathf.Clamp01(t / 0.007f) * Mathf.Exp(-t * 42f);
                    float tt = t - toeAt;
                    float toeEnv = tt <= 0f ? 0f : Mathf.Clamp01(tt / 0.008f) * Mathf.Exp(-tt * 50f) * 0.5f;
                    // knock tones, each dropping a little in pitch as it dies
                    float heel = Mathf.Sin(2f * Mathf.PI * heelHz * t * (1f - 0.8f * t)) * heelEnv;
                    float toe = tt <= 0f ? 0f : Mathf.Sin(2f * Mathf.PI * toeHz * tt * (1f - 0.8f * tt)) * toeEnv;
                    float scuff = LowPass(ref s.lp2, LowPass(ref s.lp, N(), 0.055f), 0.3f) * (heelEnv + toeEnv) * 3f;   // dark, not airy
                    return (heel + toe) * 0.35f + scuff;
                });
            }
            Steps = steps;
            Step = steps[0];
            // a blade cutting the air ("whoosh"): noise through a resonant filter whose pitch sweeps up
            // and back down, peaking a third of the way in - a clean swish, not a scrape
            Whoosh = Make("Whoosh", 0.24f, (t, s) => Swish(ref s, N(), t, 0.24f, 380f, 1700f, 0.35f) * 0.9f);
            BigWhoosh = Make("BigWhoosh", 0.38f, (t, s) => Swish(ref s, N(), t, 0.38f, 260f, 1150f, 0.3f) * 1.0f);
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
            // the Deadline Clock: a dry tick, and an alarm bell (inharmonic partials, struck fast)
            Tick = Make("Tick", 0.05f, (t, s) =>
                HighPass(ref s.lp, N(), 0.2f) * Mathf.Exp(-t * 160f) * 0.8f
                + Mathf.Sin(2f * Mathf.PI * 2400f * t) * Mathf.Exp(-t * 120f) * 0.4f);
            Bell = Make("Bell", 0.9f, (t, s) =>
            {
                float strike = Mathf.Exp(-Mathf.Repeat(t, 0.045f) * 40f);   // the hammer, 22 times a second
                return (Mathf.Sin(2f * Mathf.PI * 1850f * t) * 0.5f + Mathf.Sin(2f * Mathf.PI * 2960f * t) * 0.3f
                      + Mathf.Sin(2f * Mathf.PI * 4630f * t) * 0.15f) * (0.35f + 0.65f * strike) * Mathf.Exp(-t * 1.5f);
            });
            // skill: the world splitting, long rumble
            Boom = Make("Boom", 2.4f, (t, s) =>
                LowPass(ref s.lp, N(), 0.03f + 0.05f * Mathf.Exp(-t * 2f)) * 3.5f * Mathf.Exp(-t * 1.6f)
                + Mathf.Sin(2f * Mathf.PI * (48f - 12f * t) * t) * Mathf.Exp(-t * 1.8f) * 0.9f);
        }

        class State { public float lp, lp2, phase, low, band, grain; }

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

        // a sine whose pitch falls from f0 to f1 over `drop` seconds (a body being struck)
        static float Thump(ref State s, float t, float f0, float f1, float drop)
        {
            float f = Mathf.Lerp(f1, f0, Mathf.Exp(-t / drop));
            s.phase += 2f * Mathf.PI * f / Rate;
            return Mathf.Sin(s.phase);
        }

        // resonant band-pass (state-variable filter) on noise, centre frequency swept low -> high -> low
        static float Swish(ref State s, float x, float t, float length, float fLow, float fHigh, float peakAt)
        {
            float u = t / length;
            float rise = u < peakAt ? u / peakAt : 1f - (u - peakAt) / (1f - peakAt);
            float fc = Mathf.Lerp(fLow, fHigh, rise * rise);
            float f = 2f * Mathf.Sin(Mathf.PI * fc / Rate);
            const float q = 0.35f;   // low damping: a narrow, whistling band
            s.low += f * s.band;
            float high = x - s.low - q * s.band;
            s.band += f * high;
            float env = u < peakAt ? Mathf.Pow(u / peakAt, 1.5f) : Mathf.Pow(1f - (u - peakAt) / (1f - peakAt), 2.2f);
            return s.band * env;
        }
        static float HighPass(ref float y, float x, float a) { y += a * (x - y); return x - y; }
        static float BandNoise(ref State s, float x, float a)
        {
            s.lp += a * (x - s.lp);
            s.lp2 += a * 0.5f * (s.lp - s.lp2);
            return (s.lp - s.lp2) * 3f;
        }
    }
}

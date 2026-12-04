// Lighter rendering for the web build only. A browser runs the game on one thread through WebGL, so
// the "PC" pipeline that is fine in the Windows build can drop frames there. Scripts take about 1 ms
// a frame; the cost is rendering, so this trims rendering only:
//   SSAO off                       the renderer feature is switched off (shaders fall back cleanly)
//   shadows                        1024 map, 2 cascades, 35 m, low soft-shadow filter
//   resolution                     starts sharp (render scale 1); if the game runs slower than ~45 fps
//                                  for a few seconds, the render scale steps down by 0.1, at most to
//                                  0.7. It only ever steps down, so it never flickers between two
//                                  sizes, and it ignores time spent in a hidden or unfocused tab.
// Runs before the first scene loads; does nothing in the editor or the Windows build. (Runtime
// changes to pipeline assets in a player are not saved anywhere.)
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Combat
{
    public class WebPerformance : MonoBehaviour
    {
        public const float ShadowDistance = 35f;
        public const int ShadowCascades = 2, ShadowResolution = 1024;
        public const float MinScale = 0.7f, Step = 0.1f;
        public const float SlowFrame = 1f / 45f;      // average frame time that counts as too slow
        const float Warmup = 6f, Window = 3f;          // ignore loading hitches, then judge 3 s at a time

        float windowStart, frameSum;
        int frames;

#if UNITY_WEBGL && !UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void OnLoad()
        {
            Apply();
            var go = new GameObject("WebPerformance");
            DontDestroyOnLoad(go);
            go.AddComponent<WebPerformance>();
        }
#endif

        static UniversalRenderPipelineAsset Urp => GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;

        /// <summary>SSAO off and lighter shadows on the active pipeline. Public so it can be tried in
        /// the editor (where it changes the loaded asset: put the values back afterwards).</summary>
        public static string Apply()
        {
            var urp = Urp;
            if (!urp) return "not URP";
            urp.renderScale = 1f;
            urp.shadowDistance = ShadowDistance;
            urp.shadowCascadeCount = ShadowCascades;
            urp.mainLightShadowmapResolution = ShadowResolution;
            var soft = urp.GetType().GetField("m_SoftShadowQuality", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (soft != null) soft.SetValue(urp, SoftShadowQuality.Low);

            int off = 0;
            foreach (var data in urp.rendererDataList)
            {
                if (!data) continue;
                foreach (var feature in data.rendererFeatures)
                    if (feature && feature.isActive && feature.GetType().Name.Contains("AmbientOcclusion"))
                    {
                        feature.SetActive(false);
                        off++;
                    }
            }
            return $"shadows {ShadowResolution}/{ShadowCascades}/{ShadowDistance}, SSAO features off: {off}";
        }

        void Update()
        {
            float t = Time.realtimeSinceStartup;
            float dt = Time.unscaledDeltaTime;
            // a hidden or unfocused tab is throttled by the browser: that says nothing about the PC
            if (t < Warmup || !Application.isFocused || dt > 0.25f)
            {
                windowStart = t;
                frameSum = 0f;
                frames = 0;
                return;
            }
            frameSum += dt;
            frames++;
            if (t - windowStart < Window) return;

            float average = frameSum / Mathf.Max(1, frames);
            var urp = Urp;
            if (urp && average > SlowFrame && urp.renderScale > MinScale + 1e-3f)
                urp.renderScale = Mathf.Max(MinScale, urp.renderScale - Step);
            windowStart = t;
            frameSum = 0f;
            frames = 0;
            if (urp && urp.renderScale <= MinScale + 1e-3f) enabled = false;   // nothing left to lower
        }
    }
}

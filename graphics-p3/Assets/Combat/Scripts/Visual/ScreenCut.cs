// Drives the full-screen "space cut" shader. While any of its parameters is non-zero, a render pass
// is added to the main camera (URP render graph, before post-processing) that copies the camera
// image through the shader. The line on screen is the cut plane's vanishing line: the screen
// line through the vanishing points of two directions lying in the plane.
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace Combat
{
    public class ScreenCut : MonoBehaviour
    {
        public Material material;
        public Camera cam;

        [Header("Live parameters (animated by the skill)")]
        public float shift;      // uv the halves slide along the line
        public float glow;       // seam brightness
        public float width = 0.0035f;
        public float flash;      // 0..1 white-out
        public float desaturate; // 0..1
        [ColorUsage(false, true)] public Color color = new(3f, 4f, 6f, 1f);
        public Vector2 linePoint = new(0.5f, 0.5f);
        public Vector2 lineDir = Vector2.up;    // aspect-corrected screen direction

        public bool Active => glow > 1e-3f || flash > 1e-3f || desaturate > 1e-3f || Mathf.Abs(shift) > 1e-5f;

        static readonly int IdLine = Shader.PropertyToID("_CutLine");
        static readonly int IdAspect = Shader.PropertyToID("_CutAspect");
        static readonly int IdShift = Shader.PropertyToID("_CutShift");
        static readonly int IdGlow = Shader.PropertyToID("_CutGlow");
        static readonly int IdWidth = Shader.PropertyToID("_CutWidth");
        static readonly int IdFlash = Shader.PropertyToID("_CutFlash");
        static readonly int IdDesat = Shader.PropertyToID("_CutDesat");
        static readonly int IdColor = Shader.PropertyToID("_CutColor");

        Material runtime;
        CutPass pass;

        void OnEnable()
        {
            if (!material) return;
            runtime = new Material(material);
            pass = new CutPass(runtime);
            RenderPipelineManager.beginCameraRendering += OnBeginCamera;
        }

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
            if (runtime) Destroy(runtime);
        }

        /// <summary>Aim the screen line at the vanishing line of a plane spanned by two directions.</summary>
        public void SetLineFromPlane(Vector3 dirA, Vector3 dirB)
        {
            if (!cam) return;
            Vector3 eye = cam.transform.position;
            Vector3 p0 = cam.WorldToViewportPoint(eye + dirA.normalized * 5000f);
            Vector3 p1 = cam.WorldToViewportPoint(eye + dirB.normalized * 5000f);
            float aspect = cam.aspect;
            linePoint = new Vector2(p0.x, p0.y);
            var d = new Vector2((p1.x - p0.x) * aspect, p1.y - p0.y);
            lineDir = d.sqrMagnitude > 1e-8f ? d.normalized : Vector2.up;
        }

        void OnBeginCamera(ScriptableRenderContext ctx, Camera c)
        {
            if (c != cam || !Active || runtime == null) return;
            runtime.SetVector(IdLine, new Vector4(linePoint.x, linePoint.y, lineDir.x, lineDir.y));
            runtime.SetFloat(IdAspect, c.aspect);
            runtime.SetFloat(IdShift, shift);
            runtime.SetFloat(IdGlow, glow);
            runtime.SetFloat(IdWidth, width);
            runtime.SetFloat(IdFlash, flash);
            runtime.SetFloat(IdDesat, desaturate);
            runtime.SetColor(IdColor, color);
            c.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(pass);
        }

        class CutPass : ScriptableRenderPass
        {
            readonly Material mat;

            public CutPass(Material m)
            {
                mat = m;
                renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
                requiresIntermediateTexture = true;
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                var resources = frameData.Get<UniversalResourceData>();
                if (resources.isActiveTargetBackBuffer) return;
                TextureHandle src = resources.activeColorTexture;
                var desc = renderGraph.GetTextureDesc(src);
                desc.name = "_SpaceCutColor";
                desc.clearBuffer = false;
                TextureHandle dst = renderGraph.CreateTexture(desc);
                renderGraph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(src, dst, mat, 0), "Space Cut");
                resources.cameraColor = dst;
            }
        }
    }
}

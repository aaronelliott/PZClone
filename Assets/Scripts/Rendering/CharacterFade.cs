using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Game.Rendering
{
    /// <summary>
    /// Fades every material on this object and its children (inactive ones included,
    /// e.g. an unequipped bat) towards transparent and back. Call FadeOut / FadeIn from
    /// code, a UnityEvent or an Animation Event; calling one mid-transition reverses
    /// smoothly from wherever the fade is.
    ///
    /// Works on per-renderer material instances, so the material assets and anything
    /// else sharing them are untouched. Made for URP Lit (alpha in _BaseColor; falls back
    /// to _Color). Opaque materials are switched to Transparent while faded and put back
    /// to Opaque once fully faded in, so they don't pick up transparent sorting issues
    /// when visible.
    /// </summary>
    public class CharacterFade : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int SurfaceId = Shader.PropertyToID("_Surface");
        private static readonly int BlendId = Shader.PropertyToID("_Blend");
        private static readonly int SrcBlendId = Shader.PropertyToID("_SrcBlend");
        private static readonly int DstBlendId = Shader.PropertyToID("_DstBlend");
        private static readonly int SrcBlendAlphaId = Shader.PropertyToID("_SrcBlendAlpha");
        private static readonly int DstBlendAlphaId = Shader.PropertyToID("_DstBlendAlpha");
        private static readonly int ZWriteId = Shader.PropertyToID("_ZWrite");
        private const string TransparentKeyword = "_SURFACE_TYPE_TRANSPARENT";

        [Tooltip("How far FadeOut goes: 0 = no change, 1 = fully invisible.")]
        [SerializeField, Range(0f, 1f)] private float fadeAmount = 0.7f;
        [Tooltip("Seconds for a full fade out or in. A fade reversed part-way takes proportionally less.")]
        [SerializeField, Min(0f)] private float transitionTime = 0.5f;
        [Tooltip("Renderers under this object to leave alone (e.g. an aiming marker).")]
        [SerializeField] private List<Renderer> excludedRenderers = new List<Renderer>();

        private class FadeMaterial
        {
            public Material material;
            public int colorId;
            public float originalAlpha;
            public bool wasOpaque;
            // Opaque settings to restore once faded back in.
            public int renderQueue;
            public string renderType;
            public float srcBlend, dstBlend, srcBlendAlpha, dstBlendAlpha, zWrite, surface, blend;
        }

        private readonly List<FadeMaterial> materials = new List<FadeMaterial>();
        private float fade;       // 0 = fully visible, 1 = faded by fadeAmount
        private float targetFade;
        private bool opaqueSwitched;

        /// <summary>True while faded out or fading out.</summary>
        public bool IsFadedOut => targetFade > 0f;

        /// <summary>True while a transition is in progress.</summary>
        public bool IsTransitioning => !Mathf.Approximately(fade, targetFade);

        public float FadeAmount
        {
            get => fadeAmount;
            set
            {
                fadeAmount = Mathf.Clamp01(value);
                ApplyAlpha();
            }
        }

        public float TransitionTime
        {
            get => transitionTime;
            set => transitionTime = Mathf.Max(0f, value);
        }

        private void Awake()
        {
            foreach (Renderer rend in GetComponentsInChildren<Renderer>(true))
            {
                if (excludedRenderers.Contains(rend))
                {
                    continue;
                }

                // .materials gives this renderer its own instances.
                foreach (Material mat in rend.materials)
                {
                    int colorId = mat.HasProperty(BaseColorId) ? BaseColorId : mat.HasProperty(ColorId) ? ColorId : -1;
                    if (colorId == -1)
                    {
                        continue;
                    }

                    materials.Add(new FadeMaterial
                    {
                        material = mat,
                        colorId = colorId,
                        originalAlpha = mat.GetColor(colorId).a,
                        wasOpaque = mat.HasProperty(SurfaceId) && mat.GetFloat(SurfaceId) < 0.5f,
                        renderQueue = mat.renderQueue,
                        renderType = mat.GetTag("RenderType", false),
                        srcBlend = GetFloat(mat, SrcBlendId),
                        dstBlend = GetFloat(mat, DstBlendId),
                        srcBlendAlpha = GetFloat(mat, SrcBlendAlphaId),
                        dstBlendAlpha = GetFloat(mat, DstBlendAlphaId),
                        zWrite = GetFloat(mat, ZWriteId),
                        surface = GetFloat(mat, SurfaceId),
                        blend = GetFloat(mat, BlendId),
                    });
                }
            }
        }

        /// <summary>Fades towards transparent by FadeAmount over TransitionTime.</summary>
        public void FadeOut()
        {
            targetFade = 1f;
            if (!opaqueSwitched)
            {
                SetOpaqueMaterialsTransparent(true);
            }
            enabled = true;
        }

        /// <summary>Fades back to fully visible over TransitionTime.</summary>
        public void FadeIn()
        {
            targetFade = 0f;
            enabled = true;
        }

        private void Update()
        {
            if (!IsTransitioning)
            {
                return;
            }

            fade = transitionTime > 0f
                ? Mathf.MoveTowards(fade, targetFade, Time.deltaTime / transitionTime)
                : targetFade;
            ApplyAlpha();

            // Fully visible again: put opaque materials back so they sort and write depth normally.
            if (fade <= 0f && targetFade <= 0f && opaqueSwitched)
            {
                SetOpaqueMaterialsTransparent(false);
            }
        }

        private void ApplyAlpha()
        {
            float multiplier = 1f - fade * fadeAmount;
            foreach (FadeMaterial fm in materials)
            {
                Color c = fm.material.GetColor(fm.colorId);
                c.a = fm.originalAlpha * multiplier;
                fm.material.SetColor(fm.colorId, c);
            }
        }

        // URP Lit's own Opaque <-> Transparent (alpha blend) setup, as its material inspector does it.
        private void SetOpaqueMaterialsTransparent(bool transparent)
        {
            foreach (FadeMaterial fm in materials)
            {
                if (!fm.wasOpaque)
                {
                    continue;
                }

                Material mat = fm.material;
                if (transparent)
                {
                    mat.SetFloat(SurfaceId, 1f);
                    mat.SetFloat(BlendId, 0f); // Alpha
                    mat.SetFloat(SrcBlendId, (float)BlendMode.SrcAlpha);
                    mat.SetFloat(DstBlendId, (float)BlendMode.OneMinusSrcAlpha);
                    mat.SetFloat(SrcBlendAlphaId, (float)BlendMode.One);
                    mat.SetFloat(DstBlendAlphaId, (float)BlendMode.OneMinusSrcAlpha);
                    mat.SetFloat(ZWriteId, 0f);
                    mat.SetOverrideTag("RenderType", "Transparent");
                    mat.EnableKeyword(TransparentKeyword);
                    mat.SetShaderPassEnabled("DepthOnly", false);
                    mat.renderQueue = (int)RenderQueue.Transparent;
                }
                else
                {
                    mat.SetFloat(SurfaceId, fm.surface);
                    mat.SetFloat(BlendId, fm.blend);
                    mat.SetFloat(SrcBlendId, fm.srcBlend);
                    mat.SetFloat(DstBlendId, fm.dstBlend);
                    mat.SetFloat(SrcBlendAlphaId, fm.srcBlendAlpha);
                    mat.SetFloat(DstBlendAlphaId, fm.dstBlendAlpha);
                    mat.SetFloat(ZWriteId, fm.zWrite);
                    mat.SetOverrideTag("RenderType", fm.renderType);
                    mat.DisableKeyword(TransparentKeyword);
                    mat.SetShaderPassEnabled("DepthOnly", true);
                    mat.renderQueue = fm.renderQueue;
                }
            }
            opaqueSwitched = transparent;
        }

        private static float GetFloat(Material mat, int id)
        {
            return mat.HasProperty(id) ? mat.GetFloat(id) : 0f;
        }

        private void OnDestroy()
        {
            // Material instances made by .materials aren't freed automatically.
            foreach (FadeMaterial fm in materials)
            {
                Destroy(fm.material);
            }
        }
    }
}

using UnityEngine;
using UnityEngine.Rendering;

namespace Game.Rendering
{
    /// <summary>
    /// Feeds the WallCutout shader graph: every frame it sets two global shader vectors that describe
    /// where the target is on screen, so walls between the camera and the target cut a dithered hole
    /// around it.
    ///
    ///   _OcclusionPlayer  = (viewport x, viewport y, ground-plane depth, aspect ratio)
    ///   _OcclusionParams  = (radius, softness, depth margin, strength)
    ///   _OcclusionForward = camera forward flattened onto the ground (x, 0, z, 0)
    ///   _OcclusionPlayerWS = (target world position, feet height)
    ///
    /// The shader keeps a wall side solid when the target is on the camera side of that face, so walls
    /// behind the target stay whole at any angle. Wall tops fall back to the ground-plane depth.
    ///
    /// Values are pushed in RenderPipelineManager.beginCameraRendering, after the camera has moved
    /// in LateUpdate, so the hole never lags a frame behind the camera. Put this on the camera or on
    /// a manager object.
    /// </summary>
    public class WallOcclusionCutout : MonoBehaviour
    {
        private static readonly int OcclusionPlayerId = Shader.PropertyToID("_OcclusionPlayer");
        private static readonly int OcclusionParamsId = Shader.PropertyToID("_OcclusionParams");
        private static readonly int OcclusionForwardId = Shader.PropertyToID("_OcclusionForward");
        private static readonly int OcclusionPlayerWSId = Shader.PropertyToID("_OcclusionPlayerWS");

        [Tooltip("Point the hole centres on. A child of the player at chest height works better than the feet.")]
        [SerializeField] private Transform target;
        [Tooltip("How far the target sits above the player's feet. Walls below the feet (e.g. a ledge the " +
                 "player stands on) are never cut.")]
        [SerializeField, Min(0f)] private float heightAboveFeet = 1.1f;
        [Tooltip("Camera that gets the cutout. Leave empty to use a Camera on this object, or Camera.main.")]
        [SerializeField] private Camera gameCamera;
        [Tooltip("Hole radius as a fraction of screen height.")]
        [SerializeField, Min(0f)] private float radius = 0.12f;
        [Tooltip("Width of the dithered edge, in the same screen-height units as radius.")]
        [SerializeField, Min(0f)] private float softness = 0.04f;
        [Tooltip("World units in front of the target over which walls fade from solid to cut. " +
                 "Larger values cut walls the target is touching sooner.")]
        [SerializeField, Min(0.001f)] private float depthMargin = 0.5f;
        [Tooltip("0 = walls always solid, 1 = full cutout.")]
        [SerializeField, Range(0f, 1f)] private float strength = 1f;

        public Transform Target
        {
            get => target;
            set => target = value;
        }

        /// <summary>How far the target sits above the player's feet.</summary>
        public float HeightAboveFeet => heightAboveFeet;

        public float Radius
        {
            get => radius;
            set => radius = Mathf.Max(0f, value);
        }

        public float Strength
        {
            get => strength;
            set => strength = Mathf.Clamp01(value);
        }

        private void Awake()
        {
            if (gameCamera == null)
            {
                gameCamera = GetComponent<Camera>();
            }
            if (gameCamera == null)
            {
                gameCamera = Camera.main;
            }
        }

        private void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
            SetSolid();
        }

        private void OnBeginCameraRendering(ScriptableRenderContext context, Camera cam)
        {
            if (cam != gameCamera)
            {
                return;
            }

            if (target == null)
            {
                SetSolid();
                return;
            }

            // Depth is measured along the camera's forward flattened onto the ground, so height doesn't
            // count: with a downward-tilted camera the top of a wall behind the target is nearer the lens
            // than the target, and plain view depth would cut it.
            Vector3 flatForward = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up);
            if (flatForward.sqrMagnitude < 1e-6f)
            {
                flatForward = Vector3.ProjectOnPlane(cam.transform.up, Vector3.up); // looking straight down
            }
            flatForward.Normalize();

            Vector3 vp = cam.WorldToViewportPoint(target.position); // xy = 0..1 on screen
            float depth = Vector3.Dot(target.position, flatForward);
            float aspect = cam.pixelWidth / (float)cam.pixelHeight;
            Shader.SetGlobalVector(OcclusionPlayerId, new Vector4(vp.x, vp.y, depth, aspect));
            Shader.SetGlobalVector(OcclusionForwardId, new Vector4(flatForward.x, 0f, flatForward.z, 0f));
            Vector3 p = target.position;
            Shader.SetGlobalVector(OcclusionPlayerWSId, new Vector4(p.x, p.y, p.z, p.y - heightAboveFeet));
            SetParams(strength);
        }

        // Strength 0 makes every wall solid.
        private void SetSolid() => SetParams(0f);

        // Softness is kept above zero so the shader's smoothstep never has equal edges (a divide by zero).
        private void SetParams(float s)
        {
            Shader.SetGlobalVector(OcclusionParamsId, new Vector4(radius, Mathf.Max(softness, 0.0001f), depthMargin, s));
        }
    }
}

using UnityEngine;

namespace Game.Vision
{
    /// <summary>
    /// Shows the player's field of view on screen: what their VisionSensor can see is drawn normally,
    /// everything else muted (darker and greyer). Put it on the player next to the VisionSensor.
    ///
    /// Each frame it casts a fan of rays at eye height with the sensor's own line-of-sight rules, so walls
    /// hide what is behind them exactly as they do for CanSee, and publishes the result plus the sensor's
    /// current cones (VisionSensor.Current, so vision modifiers show up here too) as global shader values.
    /// The FieldOfView material (Assets/Materials/FieldOfView.mat, shader Hidden/Game/FieldOfView) reads
    /// them; it runs as a Full Screen Pass Renderer Feature on the URP renderer, before post-processing.
    ///
    /// Simplifications in the picture (not in CanSee): sight is tested in the horizontal plane at eye
    /// height, so the look up/down limits are not drawn, and the ground right around the player always
    /// shows as seen.
    /// </summary>
    [DefaultExecutionOrder(200)] // after the player has moved and turned this frame
    [RequireComponent(typeof(VisionSensor))]
    public class FieldOfViewDisplay : MonoBehaviour
    {
        [Tooltip("Rays in the fan around the player. More gives crisper wall edges and costs more.")]
        [SerializeField, Range(90, 2048)] private int rayCount = 720;

        [Header("Look")]
        [Tooltip("How hidden areas look before vision modifiers change it.")]
        [SerializeField] private FieldOfViewLook look = new FieldOfViewLook
        {
            hiddenBrightness = 0.35f,
            hiddenSaturation = 0.15f,
            peripheralVisibility = 0.5f,
        };
        [Tooltip("Width of the soft border at the end of each cone's range and behind walls (m).")]
        [SerializeField, Min(0.01f)] private float edgeSoftness = 0.6f;
        [Tooltip("Width of the soft border at the sides of each cone (degrees).")]
        [SerializeField, Min(0.01f)] private float angleSoftness = 4f;
        [Tooltip("Everything this close to the player always shows as seen, so the character itself is never muted (m).")]
        [SerializeField, Min(0f)] private float alwaysVisibleRadius = 1f;
        [Tooltip("How far past where a ray hit a wall still counts as seen, so the wall's own face isn't muted (m).")]
        [SerializeField, Min(0f)] private float wallFaceAllowance = 0.35f;

        private static readonly int EyeId = Shader.PropertyToID("_FovEye");
        private static readonly int ForwardId = Shader.PropertyToID("_FovForward");
        private static readonly int ConesId = Shader.PropertyToID("_FovCones");
        private static readonly int RadiiId = Shader.PropertyToID("_FovRadii");
        private static readonly int LookId = Shader.PropertyToID("_FovLook");
        private static readonly int SightMapId = Shader.PropertyToID("_FovSightMap");

        private VisionSensor sensor;
        private Texture2D sightMap;   // rayCount x 1: how far sight reaches in each horizontal direction
        private float[] sightDistances;

        private void Awake()
        {
            sensor = GetComponent<VisionSensor>();
        }

        private void OnDisable()
        {
            // w = 0 switches the effect off, so the screen isn't left muted (e.g. in the editor after Play).
            Shader.SetGlobalVector(EyeId, Vector4.zero);
        }

        private void OnDestroy()
        {
            if (sightMap != null)
            {
                Destroy(sightMap);
            }
        }

        private void LateUpdate()
        {
            VisionSettings vision = sensor.Current;
            float reach = Mathf.Max(vision.viewDistance, vision.peripheralDistance,
                                    vision.closeAwarenessActive ? vision.closeAwarenessRadius : 0f, alwaysVisibleRadius)
                          + edgeSoftness;

            UpdateSightMap(sensor.EyePosition, reach);

            Vector3 eye = sensor.EyePosition;
            Vector3 forward = sensor.transform.forward;
            forward.y = 0f;
            forward = forward.sqrMagnitude > 0.0001f ? forward.normalized : Vector3.forward;
            FieldOfViewLook currentLook = sensor.ApplyLookModifiers(look);

            Shader.SetGlobalVector(EyeId, new Vector4(eye.x, eye.y, eye.z, 1f));
            Shader.SetGlobalVector(ForwardId, new Vector4(forward.x, forward.z, edgeSoftness, angleSoftness));
            Shader.SetGlobalVector(ConesId, new Vector4(vision.viewAngle * 0.5f, vision.viewDistance,
                                                        vision.peripheralAngle * 0.5f, vision.peripheralDistance));
            Shader.SetGlobalVector(RadiiId, new Vector4(vision.closeAwarenessActive ? vision.closeAwarenessRadius : 0f,
                                                        alwaysVisibleRadius, wallFaceAllowance, 0f));
            Shader.SetGlobalVector(LookId, new Vector4(currentLook.hiddenBrightness, currentLook.hiddenSaturation,
                                                       currentLook.peripheralVisibility, 0f));
            Shader.SetGlobalTexture(SightMapId, sightMap);
        }

        /// <summary>
        /// Fills the sight map: texel i holds how far sight reaches in the horizontal direction at angle
        /// ((i + 0.5) / rayCount) * 360 - 180 degrees from +X towards +Z, which is how the shader looks it up.
        /// </summary>
        private void UpdateSightMap(Vector3 eye, float reach)
        {
            if (sightMap == null || sightMap.width != rayCount)
            {
                if (sightMap != null)
                {
                    Destroy(sightMap);
                }
                sightMap = new Texture2D(rayCount, 1, TextureFormat.RFloat, false, true)
                {
                    name = "Field Of View Sight Map",
                    wrapMode = TextureWrapMode.Repeat, // the angle wraps around
                    filterMode = FilterMode.Bilinear,
                };
                sightDistances = new float[rayCount];
            }

            for (int i = 0; i < rayCount; i++)
            {
                float angle = ((i + 0.5f) / rayCount) * 2f * Mathf.PI - Mathf.PI;
                var direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                sightDistances[i] = sensor.SightDistance(eye, direction, reach);
            }

            sightMap.SetPixelData(sightDistances, 0);
            sightMap.Apply(false);
        }
    }
}

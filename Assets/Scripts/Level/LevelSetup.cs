using System.Collections.Generic;
using System.Linq;
using Game.Player;
using Game.Rendering;
using Game.Roads;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Serialization;

namespace Game.Level
{
    /// <summary>
    /// Gets a scene ready when it starts: spawns the player and every other character at their
    /// SpawnMarkers, then points the scene's systems at the new player (camera follow, wall cutout,
    /// floor visibility). Put one in each level; characters don't need to be in the scene beforehand.
    ///
    /// Spawns in Start, not Awake: NavMeshSurface loads the NavMesh in its OnEnable, and an agent
    /// spawned before that fails to attach to it. Start still runs before any other script's Start
    /// (execution order -1000). The player is spawned first and tagged, so monsters that look the
    /// player up by tag when they spawn find it. After the markers, Monster Count more Monster Prefabs are
    /// spawned at random points on the NavMesh, none closer than Monster Min Distance From Player to the
    /// player's spawn marker.
    ///
    /// It also has a day / night toggle. By day the scene plays with its normal lighting; at night
    /// the ambient light, skybox reflections and directional lights (the sun) are switched off, so
    /// only real lights light the level. The editor always keeps the normal lighting, and the
    /// original lighting is put back when this object is destroyed (the scene stops or unloads).
    /// The toggle can be flipped while playing, from the Inspector or through IsNight.
    ///
    /// It also holds every setting for generating the map around the roads: lots, houses, fences
    /// and street lights. The scene's RoadNetwork reads them from here.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public class LevelSetup : MonoBehaviour
    {
        private const string OcclusionTargetName = "OcclusionTarget";

        [Tooltip("Spawned characters go under this. Leave empty to use (or create) an object named 'Agents'.")]
        [SerializeField] private Transform agentsParent;
        [Tooltip("Tag given to the spawned player. Monsters find the player by this tag.")]
        [SerializeField] private string playerTag = "Player";

        [Header("Monsters")]
        [Tooltip("Monster spawned at random places on the NavMesh (indoors or out, never on a roof) when the scene starts. Empty: no random monsters " +
                 "(SpawnMarkers still spawn theirs).")]
        [SerializeField] private GameObject monsterPrefab;
        [Tooltip("How many monsters to spawn at random places, on top of any placed with SpawnMarkers.")]
        [SerializeField, Min(0)] private int monsterCount = 10;
        [Tooltip("No random monster spawns closer than this to the player's start (m).")]
        [SerializeField, Min(0f)] private float monsterMinDistanceFromPlayer = 20f;
        [Tooltip("How much pathfinding Unity does each frame (NavMesh.pathfindingIterationsPerFrame; Unity's default is " +
                 "100). With many monsters, path requests queue up and monsters stand waiting; higher clears the " +
                 "queue faster at some CPU cost.")]
        [SerializeField, Min(100)] private int pathfindingIterationsPerFrame = 1000;

        // ---------- map generation (read by RoadNetwork, Rebuild Map and the Tools > Roads menu) ----------

        [Header("Lots")]
        [Tooltip("Width of each lot along the street, in metres.")]
        [SerializeField, Min(2f)] private float lotWidth = 21f;
        [Tooltip("Length of each lot back from the street, in metres. Where the street behind is too close " +
                 "for two lots back to back, both get half the space; where something else is in the way " +
                 "at the back, lots are made shorter, down to Min Lot Length.")]
        [SerializeField, Min(2f)] private float lotLength = 48f;
        [Tooltip("Lots are never made shorter than this. Where even this doesn't fit, no lot is placed.")]
        [SerializeField, Min(2f)] private float minLotLength = 21f;
        [Tooltip("Space between neighbouring lots along the street.")]
        [SerializeField, Min(0f)] private float lotGap = 1f;
        [Tooltip("Space between the sidewalk's outer edge and the front of each lot.")]
        [SerializeField, Min(0f)] private float lotSetback = 0.5f;
        [Tooltip("Distance kept free at each end of a road, next to its junctions.")]
        [SerializeField, Min(0f)] private float cornerClearance = 2f;
        [Tooltip("Material for the walkable ground plane on each lot. Empty: Assets/Materials/Roads/lot_ground.mat.")]
        [SerializeField] private Material lotGroundMaterial;

        [Header("Houses")]
        [SerializeField] private List<RoadNetwork.HouseOption> houses = new List<RoadNetwork.HouseOption>();
        [Tooltip("Front yard: gap between the front of the lot and the front of the house.")]
        [SerializeField, Min(0f)] private float frontYard = 12f;
        [Tooltip("Change to get a different mix of houses.")]
        [SerializeField] private int houseSeed;
        [Tooltip("How far each house sits above its lot's ground plane. House floors modelled at ground level " +
                 "would otherwise flicker against the lawn.")]
        [SerializeField, Min(0f)] private float houseLift = 0.03f;

        [Header("Fences")]
        [Tooltip("One fence segment, laid end to end along the boundary between neighbouring lots. " +
                 "Empty: no fences.")]
        [SerializeField] private GameObject fencePrefab;
        [Tooltip("Length of one fence segment, in metres. Segments are squeezed or stretched slightly " +
                 "so a whole number of them fills each boundary.")]
        [SerializeField, Min(0.5f)] private float fenceSegmentLength = 5f;
        [Tooltip("Lots whose facing edges are at most this far apart are neighbours and get a fence between them.")]
        [SerializeField, Min(0f)] private float fenceMaxGap = 3f;

        [Header("Street Lights")]
        [Tooltip("Placed along every road by Rebuild Map (or Tools > Roads > Place Street Lights). Its +Z " +
                 "should point where the lamp hangs out: it is turned to face the road. Empty: no street lights.")]
        [SerializeField] private GameObject streetLightPrefab;
        [Tooltip("Distance between street lights along a road, in metres. The leftover length is split " +
                 "between the two ends, so no light stands right at a junction.")]
        [SerializeField, Min(2f)] private float streetLightDistance = 25f;
        [Tooltip("Which side of the road the lights go on, looking from the road's start junction to its end.")]
        [SerializeField] private RoadNetwork.Side streetLightSide = RoadNetwork.Side.Right;
        [Tooltip("How far back from the curb, onto the sidewalk, each light stands.")]
        [SerializeField, Min(0f)] private float streetLightInset = 0.4f;

        public float LotWidth => lotWidth;
        public float LotLength => lotLength;
        public float MinLotLength => minLotLength;
        public float LotGap => lotGap;
        public float LotSetback => lotSetback;
        public float CornerClearance => cornerClearance;
        public Material LotGroundMaterial => lotGroundMaterial;
        public IReadOnlyList<RoadNetwork.HouseOption> Houses => houses;
        public float FrontYard => frontYard;
        public int HouseSeed => houseSeed;
        public float HouseLift => houseLift;
        public GameObject FencePrefab => fencePrefab;
        public float FenceSegmentLength => fenceSegmentLength;
        public float FenceMaxGap => fenceMaxGap;
        public GameObject StreetLightPrefab => streetLightPrefab;
        public float StreetLightDistance => streetLightDistance;
        public RoadNetwork.Side StreetLightSide => streetLightSide;
        public float StreetLightInset => streetLightInset;

        [Header("Lighting")]
        [Tooltip("Night: the lighting below is switched off while the game runs. Day: the scene plays with " +
                 "its normal lighting. Can be changed while playing. The editor always shows day lighting.")]
        [SerializeField] private bool isNight = true;
        [Tooltip("At night, turn the ambient light off, so only real lights light the scene.")]
        [FormerlySerializedAs("disableAmbientAtRuntime")]
        [SerializeField] private bool nightDisablesAmbient = true;
        [Tooltip("At night, turn off skybox reflections, which otherwise keep shiny surfaces lit in the dark.")]
        [FormerlySerializedAs("disableReflectionsAtRuntime")]
        [SerializeField] private bool nightDisablesReflections = true;
        [Tooltip("At night, switch off every directional light (the sun).")]
        [FormerlySerializedAs("disableDirectionalLightsAtRuntime")]
        [SerializeField] private bool nightDisablesDirectionalLights = true;

        /// <summary>The player spawned this run.</summary>
        public Transform Player { get; private set; }

        /// <summary>Night switches the scene's lighting off; day puts it back. Takes effect immediately.</summary>
        public bool IsNight
        {
            get => isNight;
            set
            {
                isNight = value;
                ApplyTimeOfDay();
            }
        }

        // The night lighting currently applied, if any.
        private bool nightApplied;

        // The scene's own lighting, saved so it can be restored when day comes or the scene stops.
        private bool lightingSaved;
        private AmbientMode savedAmbientMode;
        private Color savedAmbientSky;
        private Color savedAmbientEquator;
        private Color savedAmbientGround;
        private float savedAmbientIntensity;
        private SphericalHarmonicsL2 savedAmbientProbe;
        private float savedReflectionIntensity;
        private readonly List<Light> disabledLights = new List<Light>();

        private void Awake()
        {
            ApplyTimeOfDay();
        }

        // Lets the day / night toggle (and the night options) be changed in the Inspector while playing.
        private void OnValidate()
        {
            if (Application.isPlaying && isActiveAndEnabled)
            {
                ApplyTimeOfDay();
            }
        }

        private void ApplyTimeOfDay()
        {
            // Always go back to day lighting first, so changing the night options while playing
            // takes effect cleanly.
            if (nightApplied)
            {
                RestoreLighting();
                RestoreDirectionalLights();
                nightApplied = false;
            }

            if (!isNight)
            {
                return;
            }
            if (nightDisablesAmbient || nightDisablesReflections)
            {
                DarkenLighting();
            }
            if (nightDisablesDirectionalLights)
            {
                DisableDirectionalLights();
            }
            nightApplied = true;
        }

        // Only lights that were on are switched off, so only those are switched back on.
        private void DisableDirectionalLights()
        {
            foreach (Light light in FindObjectsByType<Light>(FindObjectsInactive.Exclude))
            {
                if (light.type == LightType.Directional && light.enabled)
                {
                    light.enabled = false;
                    disabledLights.Add(light);
                }
            }
        }

        private void RestoreDirectionalLights()
        {
            foreach (Light light in disabledLights)
            {
                if (light != null) // may already be gone if the scene is unloading
                {
                    light.enabled = true;
                }
            }
            disabledLights.Clear();
        }

        private void OnDestroy()
        {
            RestoreLighting();
            RestoreDirectionalLights();
        }

        private void DarkenLighting()
        {
            savedAmbientMode = RenderSettings.ambientMode;
            savedAmbientSky = RenderSettings.ambientSkyColor;
            savedAmbientEquator = RenderSettings.ambientEquatorColor;
            savedAmbientGround = RenderSettings.ambientGroundColor;
            savedAmbientIntensity = RenderSettings.ambientIntensity;
            savedAmbientProbe = RenderSettings.ambientProbe;
            savedReflectionIntensity = RenderSettings.reflectionIntensity;
            lightingSaved = true;

            if (nightDisablesAmbient)
            {
                // Flat black rather than just intensity 0: in Skybox mode the ambient comes from a probe
                // that intensity alone doesn't reliably clear at runtime.
                RenderSettings.ambientMode = AmbientMode.Flat;
                RenderSettings.ambientLight = Color.black;
                RenderSettings.ambientIntensity = 0f;
                RenderSettings.ambientProbe = new SphericalHarmonicsL2();
            }
            if (nightDisablesReflections)
            {
                RenderSettings.reflectionIntensity = 0f;
            }
        }

        private void RestoreLighting()
        {
            if (!lightingSaved)
            {
                return;
            }
            RenderSettings.ambientMode = savedAmbientMode;
            RenderSettings.ambientSkyColor = savedAmbientSky;
            RenderSettings.ambientEquatorColor = savedAmbientEquator;
            RenderSettings.ambientGroundColor = savedAmbientGround;
            RenderSettings.ambientIntensity = savedAmbientIntensity;
            RenderSettings.ambientProbe = savedAmbientProbe;
            RenderSettings.reflectionIntensity = savedReflectionIntensity;
            lightingSaved = false;
        }

        private void Start()
        {
            NavMesh.pathfindingIterationsPerFrame = pathfindingIterationsPerFrame;

            SpawnMarker[] markers = FindObjectsByType<SpawnMarker>(FindObjectsInactive.Exclude);
            SpawnMarker[] playerMarkers = markers.Where(m => m.IsPlayer).ToArray();
            if (playerMarkers.Length == 0)
            {
                Debug.LogError("LevelSetup: no SpawnMarker has Is Player ticked, so there's no player.", this);
            }
            else if (playerMarkers.Length > 1)
            {
                Debug.LogWarning($"LevelSetup: {playerMarkers.Length} player spawns found; using '{playerMarkers[0].name}'.", playerMarkers[0]);
            }

            if (agentsParent == null)
            {
                GameObject agents = GameObject.Find("Agents");
                agentsParent = agents != null ? agents.transform : new GameObject("Agents").transform;
            }

            // Player first, so anything spawned after can find it.
            if (playerMarkers.Length > 0)
            {
                GameObject player = Spawn(playerMarkers[0]);
                if (player != null)
                {
                    player.tag = playerTag;
                    Player = player.transform;
                    WirePlayer(Player);
                }
            }

            foreach (SpawnMarker marker in markers)
            {
                if (!marker.IsPlayer)
                {
                    Spawn(marker);
                }
            }

            Vector3? playerStart = playerMarkers.Length > 0 ? playerMarkers[0].transform.position : (Vector3?)null;
            SpawnRandomMonsters(playerStart);
        }

        // ---------- random monsters ----------

        private const int MonsterPlacementAttempts = 30;  // tries per monster before giving up on it
        private const float MonsterMinSpacing = 1f;       // keeps monsters from spawning inside each other

        /// <summary>
        /// Spawns Monster Count monsters at random points on the NavMesh (spread evenly by area), each at least
        /// Monster Min Distance From Player from the player's start and not on top of another monster.
        /// </summary>
        private void SpawnRandomMonsters(Vector3? playerStart)
        {
            if (monsterCount <= 0)
            {
                return;
            }
            if (monsterPrefab == null)
            {
                Debug.LogWarning($"LevelSetup: Monster Count is {monsterCount} but no Monster Prefab is set, so no random monsters.", this);
                return;
            }

            NavMeshTriangulation mesh = NavMesh.CalculateTriangulation();
            int triangleCount = mesh.indices.Length / 3;
            if (triangleCount == 0)
            {
                Debug.LogWarning("LevelSetup: there's no NavMesh, so no random monsters. Bake it (Rebuild Map).", this);
                return;
            }

            // Running total of triangle areas, so a random number picks a triangle in proportion to its size.
            float[] cumulativeArea = new float[triangleCount];
            float totalArea = 0f;
            for (int i = 0; i < triangleCount; i++)
            {
                Vector3 a = mesh.vertices[mesh.indices[i * 3]];
                Vector3 b = mesh.vertices[mesh.indices[i * 3 + 1]];
                Vector3 c = mesh.vertices[mesh.indices[i * 3 + 2]];
                totalArea += Vector3.Cross(b - a, c - a).magnitude * 0.5f;
                cumulativeArea[i] = totalArea;
            }

            List<Bounds> roofs = FindRoofBounds();
            float minDistanceSqr = monsterMinDistanceFromPlayer * monsterMinDistanceFromPlayer;
            var placed = new List<Vector3>(monsterCount);
            for (int n = 0; n < monsterCount; n++)
            {
                for (int attempt = 0; attempt < MonsterPlacementAttempts; attempt++)
                {
                    Vector3 point = RandomPointOnNavMesh(mesh, cumulativeArea, totalArea);
                    if (playerStart.HasValue && (point - playerStart.Value).sqrMagnitude < minDistanceSqr)
                    {
                        continue;
                    }
                    if (placed.Any(p => (p - point).sqrMagnitude < MonsterMinSpacing * MonsterMinSpacing))
                    {
                        continue;
                    }
                    if (IsOnRoof(point, roofs))
                    {
                        continue;
                    }
                    if (!NavMesh.SamplePosition(point, out NavMeshHit hit, 0.5f, NavMesh.AllAreas))
                    {
                        continue;
                    }

                    GameObject monster = Instantiate(monsterPrefab, hit.position,
                        Quaternion.Euler(0f, Random.Range(0f, 360f), 0f), agentsParent);
                    monster.name = monsterPrefab.name;
                    placed.Add(hit.position);
                    break;
                }
            }

            if (placed.Count < monsterCount)
            {
                Debug.LogWarning($"LevelSetup: only found room for {placed.Count} of {monsterCount} random monsters at least " +
                                 $"{monsterMinDistanceFromPlayer:0.#} m from the player's start. Lower Monster Min Distance " +
                                 "From Player or Monster Count, or make the map bigger.", this);
            }
        }

        // How far below a roof mesh's lowest point a NavMesh point still counts as on that roof (m).
        private const float RoofTolerance = 0.3f;

        /// <summary>
        /// World bounds of every roof mesh: renderers on or under an object tagged "Roof" (as FloorVisibility
        /// uses; the tag is usually on the roof's parent). The NavMesh is baked from render meshes, so roofs
        /// are walkable NavMesh unless excluded here.
        /// </summary>
        private static List<Bounds> FindRoofBounds()
        {
            var roofs = new List<Bounds>();
            foreach (Renderer renderer in FindObjectsByType<Renderer>(FindObjectsInactive.Exclude))
            {
                for (Transform t = renderer.transform; t != null; t = t.parent)
                {
                    if (t.CompareTag("Roof"))
                    {
                        roofs.Add(renderer.bounds);
                        break;
                    }
                }
            }
            return roofs;
        }

        /// <summary>
        /// On a roof: inside a roof mesh's footprint and no lower than its lowest edge (the eaves). Floors inside
        /// the house, including upper floors, are below the eaves, so they don't count.
        /// </summary>
        private static bool IsOnRoof(Vector3 point, List<Bounds> roofs)
        {
            foreach (Bounds b in roofs)
            {
                if (point.x >= b.min.x && point.x <= b.max.x && point.z >= b.min.z && point.z <= b.max.z
                    && point.y >= b.min.y - RoofTolerance)
                {
                    return true;
                }
            }
            return false;
        }

        private static Vector3 RandomPointOnNavMesh(NavMeshTriangulation mesh, float[] cumulativeArea, float totalArea)
        {
            int triangle = System.Array.BinarySearch(cumulativeArea, Random.value * totalArea);
            if (triangle < 0)
            {
                triangle = ~triangle; // index of the first running total above the random value
            }
            triangle = Mathf.Min(triangle, cumulativeArea.Length - 1);

            Vector3 a = mesh.vertices[mesh.indices[triangle * 3]];
            Vector3 b = mesh.vertices[mesh.indices[triangle * 3 + 1]];
            Vector3 c = mesh.vertices[mesh.indices[triangle * 3 + 2]];

            // Uniform point in the triangle: fold points from the far half of the parallelogram back in.
            float u = Random.value, v = Random.value;
            if (u + v > 1f)
            {
                u = 1f - u;
                v = 1f - v;
            }
            return a + (b - a) * u + (c - a) * v;
        }

        private GameObject Spawn(SpawnMarker marker)
        {
            if (marker.Prefab == null)
            {
                Debug.LogWarning($"LevelSetup: spawn marker '{marker.name}' has no prefab.", marker);
                return null;
            }

            GameObject go = Instantiate(marker.Prefab, marker.transform.position, marker.transform.rotation, agentsParent);
            go.name = marker.Prefab.name;
            return go;
        }

        private void WirePlayer(Transform player)
        {
            IsoCameraFollow follow = FindAnyObjectByType<IsoCameraFollow>();
            if (follow != null)
            {
                follow.SetTarget(player);
            }

            WallOcclusionCutout cutout = FindAnyObjectByType<WallOcclusionCutout>();
            if (cutout != null)
            {
                Transform chest = player.Find(OcclusionTargetName);
                if (chest == null)
                {
                    chest = new GameObject(OcclusionTargetName).transform;
                    chest.SetParent(player, false);
                    chest.localPosition = new Vector3(0f, cutout.HeightAboveFeet, 0f);
                }
                cutout.Target = chest;
            }

            FloorVisibility floors = FindAnyObjectByType<FloorVisibility>();
            if (floors != null)
            {
                floors.Player = player;
            }
        }
    }
}

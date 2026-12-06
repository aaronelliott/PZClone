using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Game.Roads
{
    /// <summary>
    /// The scene's road network: every RoadJunction, RoadSegment and Lot in the same scene, seen as a
    /// graph (junctions are nodes, roads are edges). Lives on the "Roads" object. The settings for
    /// generating lots, houses, fences and street lights are on the scene's Level Setup; the
    /// properties here read them from it.
    ///   Tools > Roads > Validate Road Network: checks the layout; problems are marked in the Scene
    ///     view and listed in this component's Inspector.
    ///   Tools > Roads > Generate Lots / Place Houses On Lots: see LotGenerator.
    /// </summary>
    [DisallowMultipleComponent]
    public class RoadNetwork : MonoBehaviour
    {
        public enum Severity { Error, Warning, Info }

        public class Issue
        {
            public Severity severity;
            public string message;
            public Object context;
            public Vector3? position;
        }

        [Serializable]
        public class HouseOption
        {
            public GameObject prefab;
            [Tooltip("Degrees to turn the house around Y so its front faces the street. The street is +Z of the lot.")]
            public float yaw;
            [Tooltip("How often this house is picked compared with the others. 0 counts as 1; remove the entry to stop using a house.")]
            [Min(0f)] public float weight = 1f;

            /// <summary>The weight to use. Unity gives entries added in the Inspector a weight of 0, so 0 means 1.</summary>
            public float Weight => weight > 0f ? weight : 1f;
        }

        public enum Side { Left, Right }

        // ---------- settings: all on the scene's Level Setup ----------

        /// <summary>The Level Setup in this scene, which holds every lot, house, fence and street light setting, or null.</summary>
        public Game.Level.LevelSetup LevelSetup
        {
            get
            {
                if (cachedSetup == null || cachedSetup.gameObject.scene != gameObject.scene)
                    cachedSetup = FindObjectsByType<Game.Level.LevelSetup>(FindObjectsInactive.Include)
                        .FirstOrDefault(s => s.gameObject.scene == gameObject.scene);
                return cachedSetup;
            }
        }
        [NonSerialized] private Game.Level.LevelSetup cachedSetup;

        /// <summary>The Level Setup to read settings from. Throws, with what to do, when the scene has none.</summary>
        public Game.Level.LevelSetup Settings => LevelSetup != null ? LevelSetup
            : throw new InvalidOperationException($"Scene '{gameObject.scene.name}' has no Level Setup. The lot, house, " +
                                                  "fence and street light settings live on it: add one (the RoadNetwork " +
                                                  "Inspector has a button for it).");

        public float LotWidth => Settings.LotWidth;
        public float LotDepth => Settings.LotLength;
        public float MinLotDepth => Settings.MinLotLength;
        public float LotGap => Settings.LotGap;
        public float LotSetback => Settings.LotSetback;
        public float CornerClearance => Settings.CornerClearance;
        public Material LotGroundMaterial => Settings.LotGroundMaterial;
        public IReadOnlyList<HouseOption> Houses => Settings.Houses;
        public float FrontYard => Settings.FrontYard;
        public int HouseSeed => Settings.HouseSeed;
        public float HouseLift => Settings.HouseLift;
        public GameObject FencePrefab => Settings.FencePrefab;
        public float FenceSegmentLength => Settings.FenceSegmentLength;
        public float FenceMaxGap => Settings.FenceMaxGap;
        public GameObject StreetLightPrefab => Settings.StreetLightPrefab;
        public float StreetLightDistance => Settings.StreetLightDistance;
        public Side StreetLightSide => Settings.StreetLightSide;
        public float StreetLightInset => Settings.StreetLightInset;

        // ---------- old settings, kept only to be copied to the Level Setup ----------
        // These were edited here before the settings moved. RoadSettingsMigration copies them to the
        // scene's Level Setup once (lot width and length excepted: the Level Setup already owned
        // those) and then sets settingsMovedToLevelSetup. Nothing else reads them.

#pragma warning disable 0414 // read only through SerializedObject
        [SerializeField, HideInInspector] private bool settingsMovedToLevelSetup;
        [SerializeField, HideInInspector] private float minLotDepth = 32f;
        [SerializeField, HideInInspector] private float lotGap = 1f;
        [SerializeField, HideInInspector] private float lotSetback = 0.5f;
        [SerializeField, HideInInspector] private float cornerClearance = 2f;
        [SerializeField, HideInInspector] private Material lotGroundMaterial;
        [SerializeField, HideInInspector] private List<HouseOption> houses = new List<HouseOption>();
        [SerializeField, HideInInspector] private float frontYard = 12f;
        [SerializeField, HideInInspector] private int houseSeed;
        [SerializeField, HideInInspector] private float houseLift = 0.03f;
        [SerializeField, HideInInspector] private GameObject fencePrefab;
        [SerializeField, HideInInspector] private float fenceSegmentLength = 5f;
        [SerializeField, HideInInspector] private float fenceMaxGap = 3f;
        [SerializeField, HideInInspector] private GameObject streetLightPrefab;
        [SerializeField, HideInInspector] private float streetLightDistance = 25f;
        [SerializeField, HideInInspector] private Side streetLightSide = Side.Right;
        [SerializeField, HideInInspector] private float streetLightInset = 0.4f;
#pragma warning restore 0414

        [NonSerialized] private List<Issue> lastIssues = new List<Issue>();
        public IReadOnlyList<Issue> LastIssues => lastIssues;

        public RoadJunction[] Junctions => InScene(FindObjectsByType<RoadJunction>(FindObjectsInactive.Exclude));
        public RoadSegment[] Roads => InScene(FindObjectsByType<RoadSegment>(FindObjectsInactive.Exclude));
        public Lot[] Lots => InScene(FindObjectsByType<Lot>(FindObjectsInactive.Exclude));

        private T[] InScene<T>(T[] all) where T : Component => all.Where(c => c.gameObject.scene == gameObject.scene).ToArray();

        // ---------- graph ----------

        /// <summary>Roads attached to a junction's exits.</summary>
        public IEnumerable<RoadSegment> RoadsAt(RoadJunction junction) =>
            Roads.Where(r => (r.StartPoint != null && r.StartPoint.Junction == junction) ||
                             (r.EndPoint != null && r.EndPoint.Junction == junction));

        /// <summary>The junction at the other end of a road, or null.</summary>
        public static RoadJunction OtherEnd(RoadSegment road, RoadJunction from)
        {
            RoadJunction a = road.StartPoint != null ? road.StartPoint.Junction : null;
            RoadJunction b = road.EndPoint != null ? road.EndPoint.Junction : null;
            return a == from ? b : b == from ? a : null;
        }

        // ---------- validation ----------

        public List<Issue> Validate()
        {
            var issues = new List<Issue>();
            RoadJunction[] junctions = Junctions;
            RoadSegment[] roads = Roads;

            CheckJunctions(junctions, issues);
            CheckRoads(roads, issues);
            CheckExits(junctions, roads, issues);
            CheckOverlaps(junctions, roads, Lots, issues);
            CheckConnectivity(junctions, roads, issues);

            lastIssues = issues.OrderBy(i => i.severity).ToList();
            return lastIssues;
        }

        private static void CheckJunctions(RoadJunction[] junctions, List<Issue> issues)
        {
            foreach (RoadJunction j in junctions)
            {
                foreach (string problem in j.Validate())
                    Add(issues, Severity.Warning, $"{j.name}: {problem}", j, j.transform.position);
            }
        }

        private static void CheckRoads(RoadSegment[] roads, List<Issue> issues)
        {
            foreach (RoadSegment road in roads)
            {
                if (road.StartPoint == null || road.EndPoint == null)
                {
                    Add(issues, Severity.Error, $"{road.name} has lost its {(road.StartPoint == null ? "start" : "end")} exit (was a junction deleted?)", road,
                        road.StartPoint != null ? road.StartPoint.Position : road.EndPoint != null ? road.EndPoint.Position : (Vector3?)null);
                    continue;
                }

                if (road.StartPoint.Profile != road.EndPoint.Profile)
                {
                    Add(issues, Severity.Warning, $"{road.name} joins exits with different road profiles " +
                        $"({NameOf(road.StartPoint.Profile)} and {NameOf(road.EndPoint.Profile)})", road, road.EndPoint.Position);
                }

                RoadProfile profile = road.Profile;
                if (profile == null) continue;
                RoadMeshBuilder.Frame[] frames = RoadMeshBuilder.Sample(road, 1f, out _);
                if (frames == null)
                {
                    Add(issues, Severity.Error, $"{road.name} has no usable spline", road, road.StartPoint.Position);
                    continue;
                }
                foreach (RoadMeshBuilder.Fold fold in RoadMeshBuilder.FindFolds(profile, frames))
                {
                    Add(issues, Severity.Error, $"{road.name} {RoadMeshBuilder.Describe(fold, profile)}", road,
                        road.transform.TransformPoint(fold.position));
                }
            }
        }

        private static void CheckExits(RoadJunction[] junctions, RoadSegment[] roads, List<Issue> issues)
        {
            var uses = new Dictionary<ConnectionPoint, int>();
            foreach (RoadSegment road in roads)
            {
                foreach (ConnectionPoint p in new[] { road.StartPoint, road.EndPoint })
                {
                    if (p == null) continue;
                    uses.TryGetValue(p, out int n);
                    uses[p] = n + 1;
                }
            }

            foreach (RoadJunction j in junctions)
            {
                foreach (ConnectionPoint exit in j.ConnectionPoints)
                {
                    uses.TryGetValue(exit, out int n);
                    if (n == 0)
                        Add(issues, Severity.Warning, $"{j.name}/{exit.name} has no road", exit, exit.Position);
                    else if (n > 1)
                        Add(issues, Severity.Error, $"{j.name}/{exit.name} has {n} roads; each exit takes one", exit, exit.Position);
                }
            }
        }

        /// <summary>
        /// Roads crossing roads, roads running through junctions, junctions overlapping, and lots
        /// overlapping any of those or each other (lots go stale when roads are moved).
        /// </summary>
        private static void CheckOverlaps(RoadJunction[] junctions, RoadSegment[] roads, Lot[] lots, List<Issue> issues)
        {
            var footprints = new List<RoadGeometry.Footprint>();
            foreach (RoadJunction j in junctions) footprints.Add(RoadGeometry.OfJunction(j));
            foreach (RoadSegment r in roads)
            {
                RoadGeometry.Footprint f = RoadGeometry.OfRoad(r);
                if (f != null) footprints.Add(f);
            }
            int layoutCount = footprints.Count;
            foreach (Lot lot in lots) footprints.Add(lot.Footprint());

            for (int i = 0; i < footprints.Count; i++)
            {
                for (int k = i + 1; k < footprints.Count; k++)
                {
                    RoadGeometry.Footprint a = footprints[i], b = footprints[k];
                    if (!a.Overlaps(b, out Vector2 where)) continue;

                    bool aRoad = a.context is RoadSegment, bRoad = b.context is RoadSegment;
                    bool lotInvolved = i >= layoutCount || k >= layoutCount;
                    string what = lotInvolved ? "overlap (regenerate lots after moving roads)"
                                : aRoad && bRoad ? "cross or overlap"
                                : aRoad || bRoad ? "overlap (a road runs through a junction)"
                                : "overlap";
                    Object context = k >= layoutCount ? b.context : a.context;
                    Add(issues, lotInvolved ? Severity.Warning : Severity.Error, $"{a.name} and {b.name} {what}", context,
                        new Vector3(where.x, 0f, where.y));
                }
            }
        }

        /// <summary>Reports when the junctions form more than one separate group.</summary>
        private static void CheckConnectivity(RoadJunction[] junctions, RoadSegment[] roads, List<Issue> issues)
        {
            if (junctions.Length < 2) return;
            var parent = new Dictionary<RoadJunction, RoadJunction>();
            foreach (RoadJunction j in junctions) parent[j] = j;

            RoadJunction Find(RoadJunction j)
            {
                while (parent[j] != j) j = parent[j] = parent[parent[j]];
                return j;
            }

            foreach (RoadSegment road in roads)
            {
                RoadJunction a = road.StartPoint != null ? road.StartPoint.Junction : null;
                RoadJunction b = road.EndPoint != null ? road.EndPoint.Junction : null;
                if (a == null || b == null || !parent.ContainsKey(a) || !parent.ContainsKey(b)) continue;
                parent[Find(a)] = Find(b);
            }

            List<List<RoadJunction>> groups = junctions.GroupBy(Find).Select(g => g.ToList()).OrderByDescending(g => g.Count).ToList();
            if (groups.Count < 2) return;

            // Point at the smaller groups: they are usually the ones that were forgotten.
            for (int i = 1; i < groups.Count; i++)
            {
                List<RoadJunction> g = groups[i];
                string names = string.Join(", ", g.Take(4).Select(j => j.name)) + (g.Count > 4 ? ", ..." : "");
                Add(issues, Severity.Info, $"{names} {(g.Count == 1 ? "is" : "are")} not connected to the main road network", g[0], g[0].transform.position);
            }
        }

        private static void Add(List<Issue> issues, Severity severity, string message, Object context, Vector3? position)
        {
            issues.Add(new Issue { severity = severity, message = message, context = context, position = position });
        }

        private static string NameOf(Object o) => o != null ? o.name : "none";

#if UNITY_EDITOR
        private void OnDrawGizmos()
        {
            if (lastIssues == null) return;
            foreach (Issue issue in lastIssues)
            {
                if (!issue.position.HasValue) continue;
                Color color = issue.severity == Severity.Error ? new Color(0.95f, 0.2f, 0.2f)
                            : issue.severity == Severity.Warning ? new Color(1f, 0.75f, 0.1f)
                            : new Color(0.3f, 0.7f, 1f);
                Vector3 p = issue.position.Value;
                Gizmos.color = color;
                Gizmos.DrawWireSphere(p, 1.5f);
                Gizmos.DrawLine(p, p + Vector3.up * 4f);
                UnityEditor.Handles.color = color;
                UnityEditor.Handles.Label(p + Vector3.up * 4.5f, issue.message);
            }
        }
#endif
    }
}

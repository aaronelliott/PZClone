using System.Collections.Generic;
using System.Linq;
using Game.Roads;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Game.EditorTools
{
    /// <summary>
    /// Lot and house generation for the active scene, using the settings on the Level Setup
    /// (on the "Roads" object).
    ///   Tools > Roads > Generate Lots: replaces every unlocked lot with a fresh set along all roads.
    ///     Locked lots, and their houses, are kept and new lots avoid them.
    ///   Tools > Roads > Place Houses On Lots: puts a house from the Level Setup's Houses list on every
    ///     lot that has none. Each house is centred across its lot, with its front FrontYard metres
    ///     back from the street, turned by its option's Yaw. A house that doesn't fit isn't used there.
    ///   Tools > Roads > Add Ground To Lots: gives every lot a walkable ground plane (Generate Lots and
    ///     Rebuild Map do this too). Rebake the NavMesh afterwards.
    ///   Tools > Roads > Fill Lawn Between Lots: one lawn plane under the box around all lots, so
    ///     every gap inside it shows lawn (Generate Lots and Rebuild Map do this too).
    /// Generate Lots also replaces the fences between neighbouring lots (see FenceTools).
    /// Lots go under a "Lots" object at the top of the scene; a lot's ground plane and house are its children.
    /// Each command can be undone in one step.
    /// </summary>
    public static class LotTools
    {
        private const string LotsParentName = "Lots";

        [MenuItem("Tools/Roads/Generate Lots")]
        private static void GenerateLots()
        {
            Scene scene = SceneManager.GetActiveScene();
            RoadNetwork network = RoadNetworkEditor.GetOrCreateNetwork(scene);
            Lot[] replace = network.Lots.Where(l => !l.Locked).ToArray();

            int withHouses = replace.Count(l => l.House != null);
            if (withHouses > 0 && !EditorUtility.DisplayDialog("Generate Lots",
                    $"This replaces {replace.Length} lots, {withHouses} of them with houses. Locked lots are kept. Continue?",
                    "Generate", "Cancel"))
                return;

            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName("Generate Lots");
            int group = Undo.GetCurrentGroup();
            string summary = GenerateLotsNow(network, scene);
            Undo.CollapseUndoOperations(group);

            Debug.Log($"LotTools: {summary}");
            SceneView.RepaintAll();
        }

        /// <summary>
        /// Replaces every unlocked lot with a fresh set (no dialog, no undo group of its own).
        /// Returns a one-line summary.
        /// </summary>
        internal static string GenerateLotsNow(RoadNetwork network, Scene scene)
        {
            Lot[] existing = network.Lots;
            Lot[] keep = existing.Where(l => l.Locked).ToArray();
            foreach (Lot lot in existing.Where(l => !l.Locked)) Undo.DestroyObjectImmediate(lot.gameObject);

            List<LotGenerator.Placement> placements = LotGenerator.Plan(network, keep);
            Transform parent = GetOrCreateRoot(scene, LotsParentName);
            int number = keep.Length;
            foreach (LotGenerator.Placement p in placements)
            {
                var go = new GameObject($"Lot {++number:000}");
                Undo.RegisterCreatedObjectUndo(go, "Generate Lots");
                go.transform.SetParent(parent, false);
                go.transform.SetPositionAndRotation(p.position, p.rotation);
                go.AddComponent<Lot>().Init(network.LotWidth, p.depth, p.road);
            }

            string ground = AddGroundNow(network);
            string fences = FenceTools.PlaceFencesNow(network, scene);
            string fill = FillLawnNow(network, scene);
            int shallow = placements.Count(p => p.depth < network.LotDepth - 0.01f);
            return $"placed {placements.Count} lots along {network.Roads.Length} roads" +
                   (shallow > 0 ? $" ({shallow} made shallower to fit)" : "") +
                   (keep.Length > 0 ? $"; kept {keep.Length} locked lots" : "") + "; " + ground + " " + fences + " " + fill;
        }

        // ---------- ground ----------

        private const string GroundMeshPath = "Assets/Roads/Meshes/Lot Ground.asset";
        private const string DefaultGroundMaterialPath = "Assets/Materials/Roads/lot_ground.mat";
        private const string GroundName = "Ground";

        [MenuItem("Tools/Roads/Add Ground To Lots")]
        private static void AddGround()
        {
            RoadNetwork network = RoadNetworkEditor.GetOrCreateNetwork(SceneManager.GetActiveScene());
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName("Add Ground To Lots");
            int group = Undo.GetCurrentGroup();
            string summary = AddGroundNow(network);
            Undo.CollapseUndoOperations(group);
            Debug.Log($"LotTools: {summary} Rebake the NavMesh so the player can walk on it.");
        }

        /// <summary>
        /// Gives every lot a walkable ground plane, or resizes the one it has. The plane covers the lot,
        /// the setback strip between the lot and the sidewalk, and half the gap to each neighbour, so
        /// there is no hole between the sidewalk and the lot or between lots. Returns a summary.
        /// </summary>
        internal static string AddGroundNow(RoadNetwork network)
        {
            Mesh quad = GetOrCreateGroundMesh();
            Material material = network.LotGroundMaterial != null
                ? network.LotGroundMaterial
                : AssetDatabase.LoadAssetAtPath<Material>(DefaultGroundMaterialPath);

            int added = 0, updated = 0;
            foreach (Lot lot in network.Lots)
            {
                LotGround ground = lot.Ground;
                GameObject go;
                if (ground == null)
                {
                    go = new GameObject(GroundName, typeof(MeshFilter), typeof(MeshRenderer), typeof(MeshCollider), typeof(LotGround));
                    Undo.RegisterCreatedObjectUndo(go, "Add Lot Ground");
                    go.transform.SetParent(lot.transform, false);
                    go.transform.SetAsFirstSibling();
                    added++;
                }
                else
                {
                    go = ground.gameObject;
                    Undo.RecordObject(go.transform, "Update Lot Ground");
                    Undo.RecordObject(go.GetComponent<MeshFilter>(), "Update Lot Ground");
                    Undo.RecordObject(go.GetComponent<MeshRenderer>(), "Update Lot Ground");
                    updated++;
                }

                // The shared quad runs from z = 0 (front) to z = -1 (back), x -0.5..0.5; scale it to size.
                Transform t = go.transform;
                t.localPosition = new Vector3(0f, 0f, network.LotSetback);
                t.localRotation = Quaternion.identity;
                t.localScale = new Vector3(lot.Width + network.LotGap, 1f, lot.Depth + network.LotSetback);

                go.GetComponent<MeshFilter>().sharedMesh = quad;
                var renderer = go.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var collider = go.GetComponent<MeshCollider>();
                if (collider == null) collider = Undo.AddComponent<MeshCollider>(go);
                collider.sharedMesh = quad;
            }

            string summary = $"ground added to {added} lots" + (updated > 0 ? $", updated on {updated}" : "") + ".";
            if (material == null) summary += $" No ground material: set Lot Ground Material on the Level Setup (or add {DefaultGroundMaterialPath}).";
            return summary;
        }

        // ---------- lawn fill ----------

        private const string LawnFillName = "Lawn Fill";
        // How far the fill sits below the lowest lot. Lots, roads and sidewalks draw over it, so it only
        // shows in the gaps; far enough apart not to flicker, too small to see as a step.
        private const float LawnFillDrop = 0.03f;

        [MenuItem("Tools/Roads/Fill Lawn Between Lots")]
        private static void FillLawn()
        {
            Scene scene = SceneManager.GetActiveScene();
            RoadNetwork network = RoadNetworkEditor.GetOrCreateNetwork(scene);
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName("Fill Lawn Between Lots");
            int group = Undo.GetCurrentGroup();
            string summary = FillLawnNow(network, scene);
            Undo.CollapseUndoOperations(group);
            Debug.Log($"LotTools: {summary} Rebake the NavMesh so the player can walk on it.");
            SceneView.RepaintAll();
        }

        /// <summary>
        /// One lawn plane covering the axis-aligned box around every lot's ground plane, just below the
        /// lowest lot, so every gap between lots, roads and sidewalks inside the box shows lawn.
        /// Replaces the previous fill. Returns a summary.
        /// </summary>
        internal static string FillLawnNow(RoadNetwork network, Scene scene)
        {
            GameObject old = scene.GetRootGameObjects().FirstOrDefault(g => g.name == LawnFillName);
            if (old != null) Undo.DestroyObjectImmediate(old);

            Lot[] lots = network.Lots;
            if (lots.Length == 0) return "no lawn fill: there are no lots.";

            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            float minY = float.MaxValue, maxY = float.MinValue;
            foreach (Lot lot in lots)
            {
                // The lot's ground plane: the lot, the setback strip and half the gap to each side.
                Transform t = lot.transform;
                float w = (lot.Width + network.LotGap) * 0.5f, front = network.LotSetback, back = -lot.Depth;
                foreach (Vector3 local in new[] { new Vector3(-w, 0f, front), new Vector3(w, 0f, front),
                                                  new Vector3(-w, 0f, back), new Vector3(w, 0f, back) })
                {
                    Vector3 p = t.TransformPoint(local);
                    minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x);
                    minZ = Mathf.Min(minZ, p.z); maxZ = Mathf.Max(maxZ, p.z);
                }
                minY = Mathf.Min(minY, t.position.y);
                maxY = Mathf.Max(maxY, t.position.y);
            }

            var go = new GameObject(LawnFillName, typeof(MeshFilter), typeof(MeshRenderer), typeof(MeshCollider));
            Undo.RegisterCreatedObjectUndo(go, "Fill Lawn");
            SceneManager.MoveGameObjectToScene(go, scene);

            // The shared quad runs from z = 0 (front) to z = -1 (back), x -0.5..0.5.
            Transform ft = go.transform;
            ft.SetPositionAndRotation(new Vector3((minX + maxX) * 0.5f, minY - LawnFillDrop, maxZ), Quaternion.identity);
            ft.localScale = new Vector3(maxX - minX, 1f, maxZ - minZ);

            Mesh quad = GetOrCreateGroundMesh();
            go.GetComponent<MeshFilter>().sharedMesh = quad;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = network.LotGroundMaterial != null
                ? network.LotGroundMaterial
                : AssetDatabase.LoadAssetAtPath<Material>(DefaultGroundMaterialPath);
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.GetComponent<MeshCollider>().sharedMesh = quad;

            string summary = $"lawn fill {maxX - minX:0} x {maxZ - minZ:0} m around all lots.";
            if (maxY - minY > 0.5f)
                summary += $" Lots range {maxY - minY:0.#} m in height; the flat fill sits under the lowest, so it won't show in gaps around higher lots.";
            return summary;
        }

        /// <summary>A flat, upward-facing 1 x 1 quad shared by every lot's ground plane.</summary>
        private static Mesh GetOrCreateGroundMesh()
        {
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(GroundMeshPath);
            if (mesh != null) return mesh;

            mesh = new Mesh { name = "Lot Ground" };
            mesh.vertices = new[]
            {
                new Vector3(-0.5f, 0f, -1f), // back left
                new Vector3(-0.5f, 0f, 0f),  // front left
                new Vector3(0.5f, 0f, 0f),   // front right
                new Vector3(0.5f, 0f, -1f),  // back right
            };
            mesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 }; // clockwise seen from above
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();

            string folder = System.IO.Path.GetDirectoryName(GroundMeshPath).Replace('\\', '/');
            if (!AssetDatabase.IsValidFolder(folder))
                AssetDatabase.CreateFolder(System.IO.Path.GetDirectoryName(folder).Replace('\\', '/'), System.IO.Path.GetFileName(folder));
            AssetDatabase.CreateAsset(mesh, GroundMeshPath);
            AssetDatabase.SaveAssets();
            return mesh;
        }

        [MenuItem("Tools/Roads/Place Houses On Lots")]
        private static void PlaceHouses()
        {
            Scene scene = SceneManager.GetActiveScene();
            RoadNetwork network = RoadNetworkEditor.GetOrCreateNetwork(scene);
            List<RoadNetwork.HouseOption> options = network.Houses.Where(h => h != null && h.prefab != null).ToList();
            if (options.Count == 0)
            {
                Selection.activeGameObject = network.Settings.gameObject;
                EditorUtility.DisplayDialog("Place Houses On Lots",
                    "Add house prefabs to the Houses list on the Level Setup (selected), then try again.", "OK");
                return;
            }

            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName("Place Houses");
            int group = Undo.GetCurrentGroup();
            string message = PlaceHousesNow(network, out int skipped);
            Undo.CollapseUndoOperations(group);

            if (skipped > 0) Debug.LogWarning($"LotTools: {message}");
            else Debug.Log($"LotTools: {message}");
        }

        /// <summary>
        /// Puts a house on every lot that has none (no dialog, no undo group of its own).
        /// Returns a summary; <paramref name="skipped"/> is the number of lots no house fitted.
        /// </summary>
        internal static string PlaceHousesNow(RoadNetwork network, out int skipped)
        {
            List<RoadNetwork.HouseOption> options = network.Houses.Where(h => h != null && h.prefab != null).ToList();
            skipped = 0;
            if (options.Count == 0) return "no houses placed: the Level Setup's Houses list is empty.";

            Lot[] lots = network.Lots.OrderBy(l => l.name).ToArray();
            int placed = 0, alreadyBuilt = 0;
            var tooBig = new Dictionary<string, Vector3>(); // prefab name -> measured size, as turned onto the lot
            float smallestDepth = float.MaxValue;
            for (int i = 0; i < lots.Length; i++)
            {
                Lot lot = lots[i];
                if (lot.House != null) { alreadyBuilt++; continue; }

                var rng = new System.Random(unchecked(network.HouseSeed * 7919 + i));
                bool done = false;
                foreach (RoadNetwork.HouseOption option in WeightedOrder(options, rng))
                {
                    if (TryPlace(lot, option, network.FrontYard, network.HouseLift, out Vector3 size)) { done = true; break; }
                    tooBig[option.prefab.name] = size;
                    smallestDepth = Mathf.Min(smallestDepth, lot.Depth);
                }
                if (done) placed++; else skipped++;
            }

            string message = $"placed {placed} houses" +
                             (alreadyBuilt > 0 ? $", {alreadyBuilt} lots already had one" : "") +
                             (skipped == 1 ? ", 1 lot left empty because no house fits it"
                              : skipped > 1 ? $", {skipped} lots left empty because no house fits them" : "") + ".";
            foreach (KeyValuePair<string, Vector3> big in tooBig)
            {
                message += $"\n{big.Key} is {big.Value.x:0.#} m wide along the street and {big.Value.z:0.#} m deep, so it needs a lot at least " +
                           $"{big.Value.x:0.#} m wide and {big.Value.z + network.FrontYard:0.#} m deep (with the {network.FrontYard:0.#} m front yard). " +
                           $"Lots are {network.LotWidth:0.#} m wide and {smallestDepth:0.#}-{network.LotDepth:0.#} m deep. " +
                           "Turn it with Yaw, or change the lot size or front yard on the Level Setup.";
            }
            return message;
        }

        /// <summary>Places the house on the lot, or returns false (placing nothing) if it doesn't fit.</summary>
        private static bool TryPlace(Lot lot, RoadNetwork.HouseOption option, float frontYard, float lift, out Vector3 size)
        {
            size = Vector3.zero;
            var house = (GameObject)PrefabUtility.InstantiatePrefab(option.prefab, lot.transform);
            Transform t = house.transform;
            t.localPosition = Vector3.zero;
            t.localRotation = Quaternion.Euler(0f, option.yaw, 0f) * option.prefab.transform.localRotation;

            if (!TryGetLocalBounds(house, lot.transform, out Vector3 min, out Vector3 max))
            {
                Object.DestroyImmediate(house);
                return false;
            }

            size = max - min;
            if (size.x > lot.Width + 0.01f || size.z + frontYard > lot.Depth + 0.01f)
            {
                Object.DestroyImmediate(house);
                return false;
            }

            // Centre across the lot, sit just above the ground plane (lift keeps floors modelled at ground
            // level from flickering against the lawn), front of the house frontYard back from the street.
            t.localPosition = new Vector3(-(min.x + max.x) * 0.5f, -min.y + lift, -frontYard - max.z);
            Undo.RegisterCreatedObjectUndo(house, "Place Houses");
            return true;
        }

        /// <summary>Box around all the house's renderers, in the lot's space.</summary>
        private static bool TryGetLocalBounds(GameObject house, Transform space, out Vector3 min, out Vector3 max)
        {
            min = Vector3.positiveInfinity;
            max = Vector3.negativeInfinity;
            Renderer[] renderers = house.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return false;

            foreach (Renderer r in renderers)
            {
                Bounds b = r.bounds;
                for (int c = 0; c < 8; c++)
                {
                    Vector3 corner = new Vector3(
                        (c & 1) == 0 ? b.min.x : b.max.x,
                        (c & 2) == 0 ? b.min.y : b.max.y,
                        (c & 4) == 0 ? b.min.z : b.max.z);
                    Vector3 local = space.InverseTransformPoint(corner);
                    min = Vector3.Min(min, local);
                    max = Vector3.Max(max, local);
                }
            }
            return true;
        }

        /// <summary>All options in a random order, with heavier ones more likely to come first.</summary>
        private static IEnumerable<RoadNetwork.HouseOption> WeightedOrder(List<RoadNetwork.HouseOption> options, System.Random rng)
        {
            var left = new List<RoadNetwork.HouseOption>(options);
            while (left.Count > 0)
            {
                float total = left.Sum(o => o.Weight);
                double pick = rng.NextDouble() * total;
                int index = 0;
                for (; index < left.Count - 1; index++)
                {
                    pick -= left[index].Weight;
                    if (pick <= 0) break;
                }
                yield return left[index];
                left.RemoveAt(index);
            }
        }

        private static Transform GetOrCreateRoot(Scene scene, string name)
        {
            GameObject root = scene.GetRootGameObjects().FirstOrDefault(g => g.name == name);
            if (root == null)
            {
                root = new GameObject(name);
                Undo.RegisterCreatedObjectUndo(root, $"Create {name}");
                SceneManager.MoveGameObjectToScene(root, scene);
            }
            return root.transform;
        }
    }
}

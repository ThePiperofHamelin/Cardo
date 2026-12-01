using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mirrorhold.E0;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Mirrorhold.E0.Editor
{
    public sealed class DryTreePlantingPreset : ScriptableObject
    {
        [SerializeField] private GameObject[] singleTrees;
        [SerializeField] private GameObject copse;
        [SerializeField, Min(1)] private int mapCellsPerTree = 17;
        [SerializeField, Min(1)] private int edgeBandCells = 2;
        [SerializeField, Range(0,1)] private float copseChance = .32f;
        [SerializeField, Min(.1f)] private float minimumSpacingInCells = .42f;
        [SerializeField] private Vector2 scaleRange = new Vector2(.70f,1.04f);
        [SerializeField] private int seed = 1207;
        [SerializeField, Min(.1f)] private float cellSize = 10f;
        [SerializeField] private float groundHeight = -.025f;

        const string Menu = "Assets/Mirrorhold/Generate Dry Tree Planting";
        const string PresetPath = "Assets/Editor/E0/DistrictDryTrees.asset";
        static readonly Vector2Int[] Neighbors = { Vector2Int.left,Vector2Int.right,Vector2Int.up,Vector2Int.down };

        [MenuItem(Menu, true)]
        private static bool IsLayoutSelected() =>
            Selection.activeObject is TextAsset && AssetDatabase.GetAssetPath(Selection.activeObject).EndsWith(".json",StringComparison.OrdinalIgnoreCase);

        [MenuItem(Menu)]
        private static void Generate()
        {
            var source = (TextAsset)Selection.activeObject;
            var preset = AssetDatabase.LoadAssetAtPath<DryTreePlantingPreset>(PresetPath);
            if (!preset) { Debug.LogError("Missing dry tree planting preset at " + PresetPath); return; }
            var layout = E0Layout.Read(source);
            if (layout.width <= 0 || layout.depth <= 0 || layout.buildings == null || layout.mainRoads == null || layout.sideRoads == null)
            {
                Debug.LogWarning("Select a Mirrorhold district layout JSON to generate a planting.", source);
                return;
            }
            var preview = EditorSceneManager.NewPreviewScene();
            try
            {
                var root = new GameObject(source.name + " Dry Trees");
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, preview);
                var count = preset.Populate(layout,root.transform);
                if (count == 0) { Debug.LogWarning("No clear outer edge or roadside planting space in " + source.name, source); return; }
                var dir = Path.GetDirectoryName(AssetDatabase.GetAssetPath(source)).Replace('\\','/');
                var path = AssetDatabase.GenerateUniqueAssetPath(dir + "/" + root.name + ".prefab");
                var asset = PrefabUtility.SaveAsPrefabAsset(root,path);
                if (!asset) throw new IOException("Could not save dry tree planting to " + path);
                Selection.activeObject = asset;
                EditorGUIUtility.PingObject(asset);
                Debug.Log("Saved " + count + " dry trees to " + path, asset);
            }
            finally { EditorSceneManager.ClosePreviewScene(preview); }
        }

        // Build in map-local space, one grid unit per cellSize. The scene can then place the whole prefab on its surface.
        internal int Populate(E0Layout layout, Transform root)
        {
            if (mapCellsPerTree < 1 || edgeBandCells < 1 || cellSize <= 0 || minimumSpacingInCells <= 0 ||
                scaleRange.x <= 0 || scaleRange.y < scaleRange.x || !copse || singleTrees == null ||
                singleTrees.Length == 0 || singleTrees.Any(tree => !tree))
                throw new InvalidOperationException("Assign the dry tree prefabs, positive spacing and an ordered scale range in the planting preset.");
            var board = new DistrictBoard(layout);
            var blocked = new HashSet<Vector2Int>();
            bool Road(Vector2Int c) => board.StreetAt(c) != Street.None;
            foreach (var cell in board.Extent.allPositionsWithin)
            {
                if (!Road(cell)) continue;
                blocked.Add(cell);
                if (Neighbors.Count(d => Road(cell+d)) >= 3)
                    foreach (var d in Neighbors) blocked.Add(cell+d);
            }
            foreach (var plot in board.Plots)
            {
                foreach (var c in plot.Bounds.allPositionsWithin) blocked.Add(c);
                var turned = new RectInt(plot.Origin,new Vector2Int(plot.Bounds.height,plot.Bounds.width));
                foreach (var c in turned.allPositionsWithin) blocked.Add(c);
                if (!plot.HasEntrance) continue;
                blocked.Add(plot.Approach);
                foreach (var d in Neighbors) blocked.Add(plot.Approach+d);
            }
            if (layout.sightline != null) foreach (var site in layout.sightline) blocked.Add(site.Cell);
            var candidates = new List<Vector2Int>();
            bool Edge(Vector2Int c) => Mathf.Min(c.x,c.y,layout.width-1-c.x,layout.depth-1-c.y) < edgeBandCells;
            foreach (var cell in board.Extent.allPositionsWithin)
                if (!blocked.Contains(cell) && (Edge(cell) || Neighbors.Any(d => Road(cell+d)))) candidates.Add(cell);

            var random = new System.Random(seed);
            for (int i = candidates.Count-1; i>0; i--) {
                int j = random.Next(i+1);
                (candidates[i],candidates[j]) = (candidates[j],candidates[i]);
            }
            float Sample(float low,float high) => Mathf.Lerp(low,high,(float)random.NextDouble());
            var origins = new List<Vector2>();
            int budget = Mathf.Max(1,Mathf.RoundToInt(layout.width*layout.depth/(float)mapCellsPerTree));
            int patchSize = copse.GetComponentsInChildren<MeshRenderer>().Length;
            foreach (var cell in candidates)
            {
                if (origins.Count >= budget) break;
                var usePatch = Edge(cell) && budget-origins.Count >= patchSize && random.NextDouble() < copseChance;
                var asset = usePatch ? copse : singleTrees[random.Next(singleTrees.Length)];
                var prop = (GameObject)PrefabUtility.InstantiatePrefab(asset,root);
                var t = prop.transform;
                t.localPosition = new Vector3((cell.x+Sample(.25f,.75f))*cellSize,groundHeight,(cell.y+Sample(.25f,.75f))*cellSize);
                t.localRotation = Quaternion.Euler(0,Sample(0,360),0);
                t.localScale = Vector3.one*(cellSize/10f*Sample(scaleRange.x,scaleRange.y));
                var additional = new List<Vector2>();
                bool fits = true;
                foreach (var tree in prop.GetComponentsInChildren<MeshRenderer>())
                {
                    Vector3 foot = tree.transform.position;
                    var pos = new Vector2(foot.x,foot.z);
                    if (origins.Concat(additional).Any(other => Vector2.Distance(pos,other) < minimumSpacingInCells*cellSize)) { fits=false; break; }
                    var bounds = tree.bounds;
                    for (int x=Mathf.FloorToInt(bounds.min.x/cellSize); x<=Mathf.FloorToInt(bounds.max.x/cellSize); x++)
                        for (int z=Mathf.FloorToInt(bounds.min.z/cellSize); z<=Mathf.FloorToInt(bounds.max.z/cellSize); z++) {
                            var square = new Vector2Int(x,z);
                            if (!board.Extent.Contains(square) || blocked.Contains(square)) fits=false;
                        }
                    if (!fits) break;
                    additional.Add(pos);
                }
                if (!fits) { Object.DestroyImmediate(prop); continue; }
                origins.AddRange(additional);
                PrefabUtility.RecordPrefabInstancePropertyModifications(t);
            }
            return origins.Count;
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using Mirrorhold.E0;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace Mirrorhold.E0.Editor
{
    [ScriptedImporter(2, "districtground")]
    public sealed class DistrictGroundImporter : ScriptedImporter
    {
        [Serializable]
        private class Recipe
        {
            public string model, material, district;
            public float cellSize;
            public bool continuousSurface;
        }

        // Unity needs both imported assets before it can construct this mesh on a clean checkout.
        static string[] GatherDependenciesFromSourceFile(string path)
        {
            var recipe = JsonUtility.FromJson<Recipe>(File.ReadAllText(path));
            return new[] { recipe.model, recipe.material };
        }

        private struct Vertex
        {
            public Vector3 p, normal;
            public Vector2 uv;
            public static Vertex Between(Vertex a, Vertex b, float t) => new Vertex {
                p = Vector3.Lerp(a.p,b.p,t), normal = Vector3.Lerp(a.normal,b.normal,t).normalized,
                uv = Vector2.Lerp(a.uv,b.uv,t)
            };
        }

        // Each input face is convex. Its original winding and texture coordinates survive the cut.
        private sealed class SurfaceMesh
        {
            private readonly List<Vector3> positions = new List<Vector3>();
            private readonly List<Vector3> normals = new List<Vector3>();
            private readonly List<Vector2> uvs = new List<Vector2>();
            private readonly List<int> indices = new List<int>();

            public void Add(List<Vertex> polygon)
            {
                if (polygon.Count < 3) return;
                int first = positions.Count;
                foreach (var v in polygon) { positions.Add(v.p); normals.Add(v.normal); uvs.Add(v.uv); }
                for (int i=1; i+1<polygon.Count; i++)
                {
                    if (Vector3.Cross(polygon[i].p-polygon[0].p,polygon[i+1].p-polygon[0].p).sqrMagnitude < 1e-10f) continue;
                    indices.Add(first); indices.Add(first+i); indices.Add(first+i+1);
                }
            }
            public void Attach(AssetImportContext ctx, GameObject item, Material material, string id)
            {
                var mesh = new Mesh { name = item.name };
                mesh.SetVertices(positions);
                mesh.SetNormals(normals);
                mesh.SetUVs(0,uvs);
                mesh.SetTriangles(indices,0);
                ctx.AddObjectToAsset(id,mesh);
                item.AddComponent<MeshFilter>().sharedMesh = mesh;
                item.AddComponent<MeshRenderer>().sharedMaterial = material;
            }
        }

        // Emit the part outside this edge. The remaining polygon advances to the next edge.
        private static List<Vertex> Split(List<Vertex> polygon, int axis, float edge, int sign, SurfaceMesh terrain)
        {
            if (polygon.Count == 0) return polygon;
            var outer = new List<Vertex>();
            var inner = new List<Vertex>();
            var a = polygon[polygon.Count-1];
            float da = sign*(a.p[axis]-edge);
            foreach (var b in polygon)
            {
                float db = sign*(b.p[axis]-edge);
                if ((da<0) != (db<0))
                {
                    var cut = Vertex.Between(a,b,da/(da-db));
                    outer.Add(cut);
                    inner.Add(cut);
                }
                (db<0 ? outer : inner).Add(b);
                a=b; da=db;
            }
            terrain.Add(outer);
            return inner;
        }

        public override void OnImportAsset(AssetImportContext ctx)
        {
            var recipe = JsonUtility.FromJson<Recipe>(File.ReadAllText(ctx.assetPath));
            ctx.DependsOnSourceAsset(recipe.district);
            var map = JsonUtility.FromJson<E0Layout>(File.ReadAllText(recipe.district));
            float unit = recipe.cellSize;
            var art = AssetDatabase.LoadAssetAtPath<GameObject>(recipe.model);
            var mesh = art.GetComponentInChildren<MeshFilter>().sharedMesh;
            var material = AssetDatabase.LoadAssetAtPath<Material>(recipe.material);
            var points = mesh.vertices;
            var normals = mesh.normals;
            var uv = mesh.uv;
            var bounds = mesh.bounds;
            // The imported block has vertical walls with an intermediate ledge. Fit each column
            // to street grade while keeping the relative depth of that ledge and the original UVs.
            Vector2Int Column(Vector3 p) => new Vector2Int(Mathf.RoundToInt(p.x*1000),Mathf.RoundToInt(p.z*1000));
            var heights = new Dictionary<Vector2Int,float>();
            foreach (var v in points)
            {
                var column = Column(v);
                if (!heights.TryGetValue(column,out float top) || v.y>top) heights[column]=v.y;
            }
            const float grade = -.025f;
            float floor = grade-unit*.45f;
            var mapped = new Vertex[points.Length];
            for (int i=0; i<points.Length; i++)
            {
                var v = points[i];
                float x = Mathf.InverseLerp(bounds.min.x,bounds.max.x,v.x)*map.width*unit;
                float z = Mathf.Lerp(-.6f,map.depth,Mathf.InverseLerp(bounds.min.z,bounds.max.z,v.z))*unit;
                float y = Mathf.Lerp(floor,grade,Mathf.InverseLerp(bounds.min.y,heights[Column(v)],v.y));
                mapped[i] = new Vertex { p=new Vector3(x,y,z), normal=normals[i], uv=uv[i] };
            }
            var terrain = new SurfaceMesh();
            var cover = new SurfaceMesh();
            Vector2Int cell = map.roadFailure.Cell;
            float left=cell.x*unit, bottom=cell.y*unit;
            var indices = mesh.triangles;
            for (int i=0; i<indices.Length; i+=3)
            {
                var face = new List<Vertex> { mapped[indices[i]],mapped[indices[i+1]],mapped[indices[i+2]] };
                if (recipe.continuousSurface)
                {
                    terrain.Add(face);
                    continue;
                }
                face = Split(face,0,left,1,terrain);
                face = Split(face,0,left+unit,-1,terrain);
                face = Split(face,2,bottom,1,terrain);
                face = Split(face,2,bottom+unit,-1,terrain);
                cover.Add(face);
            }
            var root = new GameObject(Path.GetFileNameWithoutExtension(ctx.assetPath));
            terrain.Attach(ctx,root,material,"terrain");
            if (!recipe.continuousSurface)
            {
                var patch = new GameObject(E0DistrictView.GroundCoverName);
                patch.transform.SetParent(root.transform,false);
                cover.Attach(ctx,patch,material,"cover");
            }
            ctx.AddObjectToAsset("root",root);
            ctx.SetMainObject(root);
        }
    }
}

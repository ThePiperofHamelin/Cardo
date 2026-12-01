using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;
using UnityEngine.Rendering;

namespace Mirrorhold.Editor
{
    // Recipes use the original FBX geometry, embedded materials and the translations in the artist's review scenes.
    [ScriptedImporter(1, "districtmodel")]
    public sealed class DistrictModelImporter : ScriptedImporter
    {
        [Serializable] private class Part
        {
            public string asset;
            public Vector3 offset;
            public string[] include;
        }
        [Serializable] private class Recipe
        {
            public Part[] parts;
            public int yaw;
        }

        public override void OnImportAsset(AssetImportContext ctx)
        {
            var recipe = JsonUtility.FromJson<Recipe>(File.ReadAllText(ctx.assetPath));
            var root = new GameObject(Path.GetFileNameWithoutExtension(ctx.assetPath));
            var batches = new Dictionary<Material,List<CombineInstance>>();
            var pose = Matrix4x4.Rotate(Quaternion.Euler(0, recipe.yaw, 0));
            foreach (var part in recipe.parts)
            {
                ctx.DependsOnArtifact(part.asset);
                var source = AssetDatabase.LoadAssetAtPath<GameObject>(part.asset);
                if (!source) throw new InvalidDataException("Missing model " + part.asset);
                var instance = Instantiate(source);
                try
                {
                    instance.transform.position = part.offset;
                    foreach (var filter in instance.GetComponentsInChildren<MeshFilter>())
                    {
                        if (part.include != null && part.include.Length > 0 && !part.include.Any(s => filter.name.StartsWith(s, StringComparison.Ordinal))) continue;
                        var materials = filter.GetComponent<MeshRenderer>().sharedMaterials;
                        for (int i = 0; i < filter.sharedMesh.subMeshCount; i++)
                        {
                            var material = materials[i];
                            if (!batches.TryGetValue(material, out var list))
                                batches.Add(material, list = new List<CombineInstance>());
                            list.Add(new CombineInstance { mesh = filter.sharedMesh, subMeshIndex = i,
                                transform = pose * filter.transform.localToWorldMatrix });
                        }
                    }
                    foreach (var t in instance.GetComponentsInChildren<Transform>())
                    {
                        if (!t.name.StartsWith("Port", StringComparison.Ordinal) || !t.name.Contains("_")) continue;
                        var port = new GameObject(t.name).transform;
                        port.SetParent(root.transform, false);
                        port.localPosition = pose.MultiplyPoint3x4(t.position);
                    }
                }
                finally { DestroyImmediate(instance); }
            }
            if (batches.Count == 0) throw new InvalidDataException("No meshes in " + ctx.assetPath);
            var groups = new List<CombineInstance>();
            foreach (var list in batches.Values)
            {
                var mesh = new Mesh { indexFormat = IndexFormat.UInt32 };
                mesh.CombineMeshes(list.ToArray(), true, true);
                groups.Add(new CombineInstance { mesh = mesh });
            }
            var combined = new Mesh { name = root.name, indexFormat = IndexFormat.UInt32 };
            combined.CombineMeshes(groups.ToArray(), false, false);
            foreach (var group in groups) DestroyImmediate(group.mesh);
            root.AddComponent<MeshFilter>().sharedMesh = combined;
            root.AddComponent<MeshRenderer>().sharedMaterials = batches.Keys.ToArray();
            ctx.AddObjectToAsset("geometry", combined);
            ctx.AddObjectToAsset("root", root);
            ctx.SetMainObject(root);
        }
    }
}

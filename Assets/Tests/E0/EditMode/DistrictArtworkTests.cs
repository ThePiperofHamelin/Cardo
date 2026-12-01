using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Mirrorhold.E0.Tests
{
    public sealed class DistrictArtworkTests
    {
        [Test]
        public void DriverProjectionUsesTheProjectsTransparentMaterialInThePlayer()
        {
            var material = Resources.Load<Material>("DistrictArt/DriverProjection");
            Assert.IsNotNull(material);
            Assert.AreEqual(AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/BuildingTransparentMaterial.mat"), material.parent);
            Assert.IsTrue(material.shader.isSupported);
            Assert.AreEqual(1f, material.GetFloat("_Surface"));
            Assert.AreEqual(0f, material.GetFloat("_ZWrite"));
            Assert.GreaterOrEqual(material.renderQueue, 3000);
            Assert.That(material.GetColor("_BaseColor").a, Is.InRange(.1f, .9f));
        }

        [Test]
        public void E1KeepsTheEditableParcelNames()
        {
            var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenPreviewScene("Assets/Scenes/E1.unity");
            try
            {
                var parcels = scene.GetRootGameObjects().Single(g => g.name == "Surface plan").transform.Find("Parcels");
                foreach (Transform parcel in parcels)
                {
                    Assert.IsNotNull(parcel.Find("Parcel nameplate"), parcel.name);
                    Assert.That(parcel.GetComponentsInChildren<RectTransform>(true).Any(t => t.parent == parcel && parcel.name.EndsWith(t.name)),Is.True,parcel.name);
                }
            }
            finally { UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene); }
        }

        [TestCase("E0")]
        [TestCase("E1")]
        public void ModelsFitAndStreetMeshesMeetEveryOpenPort(string level)
        {
            var layout = E0Layout.Read(AssetDatabase.LoadAssetAtPath<TextAsset>($"Assets/{level}/{level}District.json"));
            var board = new DistrictBoard(layout);
            var root = new GameObject("Model verification");
            try
            {
                foreach (var p in board.Plots)
                {
                    var parcel = new GameObject(p.Id).transform;
                    parcel.SetParent(root.transform, false);
                    DistrictArtwork.PlacePlot(p,parcel,10);
                    var art = parcel.GetChild(0);
                    var renderer = art.GetComponent<MeshRenderer>();
                    Assert.That(art.GetComponent<MeshFilter>().sharedMesh.vertexCount, Is.GreaterThan(24), p.Id);
                    Assert.That(renderer.sharedMaterials.All(m => m && m.shader && m.shader.isSupported), Is.True, p.Id);
                    var b = renderer.bounds;
                    Assert.That(Mathf.Max(-b.min.x,b.max.x), Is.LessThanOrEqualTo(5*p.Definition.width+.25f),p.Id);
                    Assert.That(Mathf.Max(-b.min.z,b.max.z), Is.LessThanOrEqualTo(5*p.Definition.depth+.25f),p.Id);
                    if (!p.HasEntrance) continue;
                    var pos = art.GetChild(0).position;
                    Vector2 offset = (Vector2)p.EntranceCell + Vector2.one*.5f - p.Bounds.center + (Vector2)p.EntranceNormal*.5f;
                    Assert.That(Vector2.Distance(new Vector2(pos.x,pos.z), offset*10),Is.LessThan(.02f),p.Id);
                }
                var streets = new GameObject("Streets").transform;
                streets.SetParent(root.transform,false);
                DistrictArtwork.RefreshRoads(board,streets,10);
                VerifyMeshes(board,streets);
                Assert.AreEqual(7, DistrictArtwork.RoadMask(board,new Vector2Int(5,7)), "F7");
                Assert.AreEqual(5, DistrictArtwork.RoadMask(board,new Vector2Int(16,5)), "Q9 connects to the factory");
                Assert.AreEqual(11, DistrictArtwork.RoadMask(board,new Vector2Int(7,7)), "H7 opens north to warehouse");
                Assert.IsTrue(board.TryRotate(layout.warehouse,1,out _));
                DistrictArtwork.RefreshRoads(board,streets,10);
                Assert.AreEqual(10, DistrictArtwork.RoadMask(board,new Vector2Int(7,7)), "H7 closes its old gate");
                Assert.AreEqual(7, DistrictArtwork.RoadMask(board,new Vector2Int(5,9)), "F5 opens east to the rotated warehouse");
                Assert.IsTrue(board.TryRotate("factory",-1,out _));
                var factory = board.Find("factory");
                Assert.AreEqual(new Vector2Int(14,3),factory.Approach, "Factory dock faces O11");
                Assert.AreEqual(0,DistrictArtwork.RoadMask(board,new Vector2Int(16,5)) & 4, "Q9 closes south");
                Assert.AreEqual(2,DistrictArtwork.RoadMask(board,factory.Approach) & 2, "O11 opens east");
                if (level == "E1")
                {
                    Assert.IsTrue(board.TrySwap("garage","ramp-pad",out _,true));
                    Assert.AreEqual(0,DistrictArtwork.RoadMask(board,new Vector2Int(9,7)) & 4, "J7 closes south");
                    Assert.AreEqual(4,DistrictArtwork.RoadMask(board,new Vector2Int(11,11)) & 4, "L3 opens to the relocated ramp");
                }
                DistrictArtwork.RefreshRoads(board,streets,10);
                VerifyMeshes(board,streets);
            }
            finally { Object.DestroyImmediate(root); }
        }

        private static void VerifyMeshes(DistrictBoard board, Transform streets)
        {
            foreach (var c in board.Extent.allPositionsWithin)
            {
                if (board.StreetAt(c) == Street.None) continue;
                var cell = streets.Find(((char)('A' + c.x)).ToString() + (board.Extent.height-c.y));
                Assert.AreEqual(1,cell.childCount,cell.name);
                int physicalMask = 0;
                foreach (Transform port in cell.GetChild(0))
                {
                    var point = cell.InverseTransformPoint(port.position);
                    Assert.AreEqual(5, new Vector2(point.x,point.z).magnitude,.02,cell.name);
                    physicalMask |= Mathf.Abs(point.x)>2 ? (point.x>0 ? 2 : 8) : (point.z>0 ? 1 : 4);
                }
                Assert.AreEqual(DistrictArtwork.RoadMask(board,c),physicalMask,cell.name);
            }
        }
    }
}

using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Mirrorhold.E0.Tests
{
    public sealed class TeamSceneTests
    {
        [TestCase("MainGame")]
        [TestCase("E0")]
        [TestCase("E1")]
        public void MapOpensNorthUpWith45DegreePitch(string level)
        {
            var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/" + level + ".unity");
            try
            {
                var camera = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Camera>()).Single();
                Assert.IsTrue(camera.orthographic);
                Assert.Less(Quaternion.Angle(Quaternion.Euler(45, 0, 0), camera.transform.rotation), .05f);
                Vector3 origin = camera.WorldToViewportPoint(Vector3.zero);
                Vector3 north = camera.WorldToViewportPoint(Vector3.forward);
                Vector3 east = camera.WorldToViewportPoint(Vector3.right);
                Assert.Greater(north.y, origin.y);
                Assert.AreEqual(origin.x, north.x, .0001f);
                Assert.Greater(east.x, origin.x);
                Assert.AreEqual(origin.y, east.y, .0001f);
                var rig = camera.GetComponent("CameraMain");
                if (rig)
                {
                    var settings = new SerializedObject(rig);
                    var start = settings.FindProperty("newPositions").GetArrayElementAtIndex(0).vector3Value;
                    var focus = (Transform)settings.FindProperty("rotationCenter").objectReferenceValue;
                    Assert.Less(Vector3.Distance(start, camera.transform.position), .001f);
                    Assert.Less(Vector3.Angle(camera.transform.forward, focus.position - start), .05f);
                }
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        [Test]
        public void PlayerEntersThroughTheTeamMenuAndProjectorIntro()
        {
            CollectionAssert.AreEqual(new[] { "Assets/E0/Scenes/Menu.unity", "Assets/Scenes/E0Intro.unity", "Assets/Scenes/E0.unity" },
                EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray());
            var menu = EditorSceneManager.OpenPreviewScene(EditorBuildSettings.scenes[0].path);
            try
            {
                var native = menu.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<MonoBehaviour>(true))
                    .Single(c => c && c.GetType().Name == "MainMenu");
                Assert.AreEqual("E0Intro", new SerializedObject(native).FindProperty("SceneToPlay").stringValue);
            }
            finally { EditorSceneManager.ClosePreviewScene(menu); }
        }

        [Test]
        public void TrafficUsesTheVisualPrefabInsideTheOriginalIntroCinemaBars()
        {
            var intro = EditorSceneManager.OpenPreviewScene("Assets/Scenes/E0Intro.unity");
            var district = EditorSceneManager.OpenPreviewScene("Assets/Scenes/E0.unity");
            try
            {
                var seq = intro.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<MonoBehaviour>(true))
                    .Single(b => b && b.GetType().Name == "IntroSequence");
                var bars = (GameObject)new SerializedObject(seq).FindProperty("cinemaBars").objectReferenceValue;
                var film = bars.GetComponentsInChildren<MonoBehaviour>(true).Single(b => b && b.GetType().Name == "FilmOverlay");
                var shared = PrefabUtility.GetCorrespondingObjectFromSource(film.gameObject);
                Assert.IsNotNull(shared);
                var desk = district.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<E0CouncilDesk>()).Single();
                Assert.AreEqual(shared, new SerializedObject(desk).FindProperty("cinemaBarsPrefab").objectReferenceValue);
                Assert.IsNotNull(bars.GetComponent<AudioSource>().clip);
                Assert.IsNull(shared.GetComponentInChildren<AudioSource>());
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(district);
                EditorSceneManager.ClosePreviewScene(intro);
            }
        }

        [TestCase("Assets/Scenes/E0Intro.unity")]
        [TestCase("Assets/Scenes/E0.unity")]
        [TestCase("Assets/E0/Scenes/Menu.unity")]
        public void PlayableScenesResolveEveryBehaviour(string path)
        {
            var scene = EditorSceneManager.OpenPreviewScene(path);
            try
            {
                foreach (var t in scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)))
                    Assert.AreEqual(0, GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject), path + " / " + t.name);
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        [TestCase("Assets/E0/Scenes/Menu.unity")]
        [TestCase("Assets/Scenes/E0Intro.unity")]
        [TestCase("Assets/Scenes/E0.unity")]
        public void AllAuthoredTextUsesTheOpeningTypefaceExceptTheItalicDialogue(string path)
        {
            var scene = EditorSceneManager.OpenPreviewScene(path);
            try
            {
                var labels = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<MonoBehaviour>(true))
                    .Where(c => c && c.GetType().Name == "TextMeshProUGUI").ToArray();
                Assert.IsNotEmpty(labels);
                foreach (var label in labels)
                {
                    bool dialogue = path.EndsWith("E0Intro.unity") && label.name == "introText";
                    var data = new SerializedObject(label);
                    string face = dialogue ? "Baskervville-Italic" : "Baskervville-Regular";
                    Assert.AreEqual(face + " SDF", data.FindProperty("m_fontAsset").objectReferenceValue.name, label.name);
                    Assert.AreEqual(face + " Atlas Material", data.FindProperty("m_sharedMaterial").objectReferenceValue.name, label.name);
                    Assert.AreEqual(0, data.FindProperty("m_fontStyle").intValue, label.name);
                }
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        [Test]
        public void DistrictUsesTheTeamCameraGridCursorBuildingAndPauseMenu()
        {
            var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/E0.unity");
            try
            {
                var components = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<MonoBehaviour>(true)).Where(c => c).ToArray();
                foreach (var name in new[] { "CameraMain", "CellIndicator", "PauseMenu", "ObjectSelector", "StudioListener" })
                    Assert.AreEqual(1, components.Count(c => c.GetType().Name == name && c.gameObject.activeSelf), name);
                var desk = new SerializedObject(components.OfType<E0CouncilDesk>().Single());
                Assert.AreEqual("Assets/Prefabs/Building.prefab", AssetDatabase.GetAssetPath(desk.FindProperty("buildingPrefab").objectReferenceValue));
                Assert.NotNull(Resources.Load<GameObject>("DistrictArt/Market"));
                var grid = (Grid)desk.FindProperty("districtGrid").objectReferenceValue;
                Assert.AreEqual("Assets/Prefabs/GridParent.prefab", PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(grid.gameObject));
                Assert.IsTrue(((Camera)desk.FindProperty("planCamera").objectReferenceValue).GetComponent<AudioListener>());
                foreach (var cue in new[] { "rotation", "pickup", "drop" })
                    Assert.IsInstanceOf<AudioClip>(desk.FindProperty("placementAudio." + cue).objectReferenceValue);
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }
    }
}

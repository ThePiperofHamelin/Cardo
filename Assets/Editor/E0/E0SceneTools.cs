using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Grid_System;
using Mirrorhold.Planning;
using Mirrorhold.BuildingDescriptions;
using Mirrorhold.E0;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Mirrorhold.E0.Editor
{
    public static class E0SceneTools
    {
        public const string ScenePath = "Assets/Scenes/E0.unity";
        private const string Menu = "Assets/E0/Scenes/Menu.unity";
        private const string Intro = "Assets/Scenes/E0Intro.unity";
        private static readonly string[] Chapters = { Menu, Intro, ScenePath };

        [MenuItem("Mirrorhold/Open E0 Tutorial")]
        public static void Open()
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                EditorSceneManager.OpenScene(ScenePath);
        }

        [MenuItem("Mirrorhold/Open E0 Main Menu")]
        public static void OpenMenu()
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                EditorSceneManager.OpenScene(Menu);
        }

        private static IEnumerable<T> Components<T>(Scene scene) where T : Component =>
            scene.GetRootGameObjects().SelectMany(go => go.GetComponentsInChildren<T>(true));

        private static void Assign(UnityEngine.Object target, string field, UnityEngine.Object value)
        {
            if (!value) throw new InvalidOperationException("Missing " + field);
            var so = new SerializedObject(target);
            so.FindProperty(field).objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void Save(Scene scene)
        {
            if (!EditorSceneManager.SaveScene(scene)) throw new IOException(scene.path);
        }

        public static void CreateScene()
        {
            if (File.Exists(ScenePath) || File.Exists(Menu))
                throw new IOException("An E0 scene already exists.");
            if (!AssetDatabase.CopyAsset("Assets/Scenes/MainGame.unity", ScenePath) ||
                !AssetDatabase.CopyAsset("Assets/Scenes/Menu.unity", Menu))
                throw new IOException("Cannot copy team scenes.");

            var menu = EditorSceneManager.OpenScene(Menu);
            var mainMenu = new SerializedObject(Components<MainMenu>(menu).Single());
            mainMenu.FindProperty("SceneToPlay").stringValue = "E0Intro";
            mainMenu.ApplyModifiedPropertiesWithoutUndo();
            ConfigureMenuSettings(menu);
            Save(menu);

            var intro = EditorSceneManager.OpenScene(Intro);
            var sequence = Components<IntroSequence>(intro).Single();
            var exit = sequence.gameObject.AddComponent<E0IntroExit>();
            UnityEventTools.AddPersistentListener(sequence.onFinished, exit.EnterDistrict);
            Save(intro);

            var scene = EditorSceneManager.OpenScene(ScenePath);
            foreach (var demo in Components<ObjectManipulator>(scene))
            {
                demo.gameObject.SetActive(false);
                PrefabUtility.RecordPrefabInstancePropertyModifications(demo.gameObject);
            }
            var grid = Components<Grid>(scene).Single();
            grid.cellSize = new Vector3(10, 0, 10);
            grid.transform.position = Vector3.zero;
            PrefabUtility.RecordPrefabInstancePropertyModifications(grid);
            PrefabUtility.RecordPrefabInstancePropertyModifications(grid.transform);

            var mapAsset = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/E0/E0District.json");
            var layout = E0Layout.Read(mapAsset);
            var floor = Components<MeshCollider>(scene).Single(c => c.gameObject.layer == 6);
            var size = floor.sharedMesh.bounds.size;
            floor.transform.position = new Vector3(layout.width * 5, -.36f, layout.depth * 5);
            floor.transform.localScale = new Vector3(layout.width * 10 / size.x, 1, layout.depth * 10 / size.z);
            PrefabUtility.RecordPrefabInstancePropertyModifications(floor.transform);

            var rig = Components<CameraMain>(scene).Single();
            var cam = rig.GetComponent<Camera>();
            if (!cam.GetComponent<AudioListener>()) cam.gameObject.AddComponent<AudioListener>();
            var focus = new GameObject("District camera focus").transform;
            focus.position = new Vector3(layout.width * 5, 0, layout.depth * 5);
            rig.rotationCenter = focus;
            rig.panning = true;
            rig.freeCam = false;
            rig.baseSpeed = 55f;
            cam.transform.rotation = Quaternion.Euler(45f, 0f, 0f);
            cam.transform.position = focus.position - cam.transform.forward * 260;
            rig.newPositions = new List<Vector3> { cam.transform.position };
            cam.orthographic = true;
            cam.rect = E0DeskHud.MapViewport;
            cam.orthographicSize = DistrictFraming.Fit(cam, new Vector3(layout.width * 5f, 5f, layout.depth * 5f), 7f);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(.34f, .39f, .38f);
            var cursor = Components<CellIndicator>(scene).Single();
            var follower = cursor.GetComponent<FollowMouseOnGrid>();
            Assign(follower, "sceneCamera", cam);
            Assign(follower, "grid", grid);
            cursor.transform.position += Vector3.up * 1.1f;
            PrefabUtility.RecordPrefabInstancePropertyModifications(cursor.transform);
            var selector = Components<ObjectSelector>(scene).Single();
            var desk = new GameObject("E0 Council Desk").AddComponent<E0CouncilDesk>();
            PlaceGround(desk);
            var landmarks = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/E0/E0SurfaceLandmarks.prefab");
            var dressing = (GameObject)PrefabUtility.InstantiatePrefab(landmarks, desk.transform);
            Assign(desk, "surfaceLandmarks", dressing.transform);
            Assign(desk, "districtGrid", grid);
            Assign(desk, "planCamera", cam);
            Assign(desk, "selectorObject", selector.gameObject);
            Assign(desk, "gridCursor", cursor.gameObject);
            Assign(desk, "buildingPrefab", AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Building.prefab"));
            Assign(desk, "approvalProfile", AssetDatabase.LoadAssetAtPath<ApprovalProfile>("Assets/E0/Resources/E0Approval.asset"));
            Assign(desk, "layerViewPrefab", AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Planning/MapLayerView.prefab").GetComponent<MapLayerView>());
            Assign(desk, "approvalSidebar", AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Planning/ApprovalSidebar.prefab").GetComponent<ApprovalSidebar>());
            Assign(desk, "cinemaBarsPrefab", AssetDatabase.LoadAssetAtPath<GameObject>("Assets/E0/CinemaBars.prefab"));
            Assign(desk, "regularFont", AssetDatabase.LoadAssetAtPath<Font>("Assets/TextMesh Pro/Resources/Fonts & Materials/Baskervville-Regular.ttf"));
            var hover = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/BuildingDescriptions/BuildingHoverTooltip.prefab");
            Assign(desk, "buildingHoverPrefab", hover.GetComponent<BuildingHoverTooltip>());
            AssignRecordings(desk);
            Assign(desk, "districtLayout", mapAsset);
            Assign(desk, "whiteboxMaterial", AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/BuildingMaterial.mat"));
            ConfigurePauseSettings(scene);
            Save(scene);
            EditorBuildSettings.scenes = Chapters.Select(path => new EditorBuildSettingsScene(path, true)).ToArray();
            AssetDatabase.SaveAssets();
            Debug.Log("Team menu, Intro and E0 district scenes connected.");
        }

        internal static void PlaceGround(E0CouncilDesk desk)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/E0/E0LaunchGround.districtground");
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(model,desk.transform);
            Assign(desk,"surfaceGround",instance.transform);
        }

        private static void AssignRecordings(E0CouncilDesk desk)
        {
            Assign(desk, "placementAudio.rotation", AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/Rotation.wav"));
            Assign(desk, "placementAudio.pickup", AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/Drag.wav"));
            Assign(desk, "placementAudio.drop", AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/Relocate.wav"));
        }

        internal static void ConfigureMenuSettings(Scene scene)
        {
            var navigation = Components<SettingsNavigation>(scene).Single();
            var open = Components<Button>(scene).Single(b => b.name == "SettingsButton");
            var home = open.GetComponentsInParent<Transform>(true).Single(t => t.name == "MainScreen");
            BindSettings(navigation, home.gameObject, open, navigation.OpenSettings);
        }

        internal static void ConfigurePauseSettings(Scene scene)
        {
            var pause = Components<PauseMenu>(scene).Single();
            var home = (GameObject)new SerializedObject(pause).FindProperty("PauseMenuObject").objectReferenceValue;
            var navigation = Components<SettingsNavigation>(scene).SingleOrDefault();
            if (!navigation)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/E0/E0PauseSettings.prefab");
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, home.transform.parent);
                instance.name = "Settings Menu";
                instance.SetActive(false);
                PrefabUtility.RecordPrefabInstancePropertyModifications(instance);
                navigation = instance.GetComponent<SettingsNavigation>();
            }
            Assign(pause, "settings", navigation);
            Assign(pause, "settingsMusicPrefab", AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/MusicManager.prefab").GetComponent<MusicManager>());
            var open = home.GetComponentsInChildren<Button>(true).Single(b => b.name == "SettingsButton");
            BindSettings(navigation, home, open, pause.OpenSettings);
        }

        private static void BindSettings(SettingsNavigation navigation, GameObject home, Button open, UnityAction openAction)
        {
            Assign(navigation, "returnScreen", home);
            PrefabUtility.RecordPrefabInstancePropertyModifications(navigation);
            SetNavigationAction(open, openAction);
            var back = navigation.GetComponentsInChildren<Button>(true).Single(b => b.name == "BackButton");
            SetNavigationAction(back, navigation.Back);
        }

        private static void SetNavigationAction(Button button, UnityAction action)
        {
            for (int i = button.onClick.GetPersistentEventCount() - 1; i >= 0; i--)
            {
                var target = button.onClick.GetPersistentTarget(i);
                string method = button.onClick.GetPersistentMethodName(i);
                if (target == (UnityEngine.Object)action.Target && method == action.Method.Name) return;
                if ((target is GameObject && method == "SetActive") || (!target && method == "PlayGame"))
                    UnityEventTools.RemovePersistentListener(button.onClick, i);
            }
            UnityEventTools.AddPersistentListener(button.onClick, action);
            PrefabUtility.RecordPrefabInstancePropertyModifications(button);
        }

        [DrawGizmo(GizmoType.Selected | GizmoType.NonSelected)]
        private static void DrawPlan(E0CouncilDesk desk, GizmoType type)
        {
            if (Application.isPlaying) return;
            var data = new SerializedObject(desk);
            var asset = data.FindProperty("districtLayout").objectReferenceValue as TextAsset;
            var grid = data.FindProperty("districtGrid").objectReferenceValue as Grid;
            if (!asset || !grid) return;
            foreach (PlotDefinition plot in E0Layout.Read(asset).buildings)
            {
                var origin = grid.CellToWorld(new Vector3Int(plot.x, 0, plot.z));
                var end = grid.CellToWorld(new Vector3Int(plot.x + plot.width, 0, plot.z + plot.depth));
                Gizmos.color = plot.movable ? Color.yellow : Color.gray;
                Gizmos.DrawWireCube((origin + end) * .5f + Vector3.up, end - origin + Vector3.up * 2);
            }
        }

        public static void BuildPlayer()
        {
            string target = Environment.GetEnvironmentVariable("MIRRORHOLD_E0_PLAYER");
            if (string.IsNullOrEmpty(target) || File.Exists(target))
                throw new IOException("A new Windows player path is required.");
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(target)));
            var result = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = Chapters, locationPathName = target, target = BuildTarget.StandaloneWindows64
            });
            if (result.summary.result != BuildResult.Succeeded) throw new InvalidOperationException(result.summary.result.ToString());
            Debug.Log("Built team Menu, E0Intro and E0. Bytes " + result.summary.totalSize);
        }
    }
}

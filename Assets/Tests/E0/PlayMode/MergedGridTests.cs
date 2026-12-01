#if UNITY_EDITOR
using System.Collections;
using Mirrorhold.E0;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace Mirrorhold.E0.Tests
{
    public sealed class MergedGridTests
    {
        private GameObject root;
        private static readonly Vector3 Origin = new Vector3(340, 15, 340);

        [SetUp]
        public void SetUp() => root = new GameObject("Grid interaction test");

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(root);

        private GameObject CreateBuilding()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Building.prefab");
            var building = Object.Instantiate(prefab, Origin, Quaternion.identity, root.transform);
            var settings = new SerializedObject((Component)building.GetComponent<IPlanBuilding>());
            settings.FindProperty("rotationTime").floatValue = .08f;
            settings.FindProperty("rotationEvent").boxedValue = default(FMODUnity.EventReference);
            settings.ApplyModifiedPropertiesWithoutUndo();
            return building;
        }

        [UnityTest]
        public IEnumerator FreeBuildingCancelsBlockedTurnAndCanTurnAgain()
        {
            var building = CreateBuilding();
            building.transform.localScale = new Vector3(.8f, .8f, 3.8f);
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.SetParent(root.transform);
            wall.transform.position = Origin + Vector3.right * 1.4f;
            wall.transform.localScale = Vector3.one * .5f;
            yield return null;

            var controls = building.GetComponent<IPlanBuilding>();
            controls.AnimateQuarterTurn(1);
            for (int i = 0; i < 12; i++) yield return new WaitForFixedUpdate();
            Assert.That(Quaternion.Angle(building.transform.rotation, Quaternion.identity), Is.LessThan(.05f));

            wall.SetActive(false);
            controls.AnimateQuarterTurn(-1);
            controls.AnimateQuarterTurn(-1);
            for (int i = 0; i < 12; i++) yield return new WaitForFixedUpdate();
            Assert.That(Quaternion.Angle(building.transform.rotation, Quaternion.Euler(0, -90, 0)), Is.LessThan(.05f));
        }

        [UnityTest]
        public IEnumerator AttachedPlotKeepsBothQuickTurns()
        {
            var building = CreateBuilding();
            var plot = new GameObject("District plot").transform;
            plot.SetParent(root.transform);
            plot.position = Origin;
            building.transform.SetParent(plot, true);
            var controls = building.GetComponent<IPlanBuilding>();
            controls.AttachToPlot(plot, default);
            yield return null;

            controls.AnimateQuarterTurn(1);
            controls.AnimateQuarterTurn(1);
            yield return new WaitForSeconds(.4f);
            Assert.That(Quaternion.Angle(plot.rotation, Quaternion.Euler(0, 180, 0)), Is.LessThan(.05f));
        }

        [UnityTest]
        public IEnumerator PointerAndBuildingUseTheSameGridWithDifferentPivotOffsets()
        {
            var building = CreateBuilding();
            var cursor = building.GetComponent<IPlanCursor>();
            var follower = (Component)cursor;
            root.transform.position = Origin;
            building.transform.position = Origin;
            var grid = root.AddComponent<Grid>();
            grid.cellSize = new Vector3(10, 0, 10);
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.SetParent(root.transform, false);
            floor.transform.localScale = new Vector3(100, .1f, 100);
            floor.layer = 6;
            var camera = new GameObject("Grid camera").AddComponent<Camera>();
            camera.transform.SetParent(root.transform, false);
            camera.transform.localPosition = new Vector3(0, 160, 0);
            camera.transform.rotation = Quaternion.Euler(90, 0, 0);
            camera.orthographic = true;
            camera.orthographicSize = 50;
            camera.farClipPlane = 300;
            var settingsBefore = InputSystem.settings.editorInputBehaviorInPlayMode;
            var focusBefore = InputSystem.settings.backgroundBehavior;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            var mouse = InputSystem.AddDevice<Mouse>();
            var actions = ScriptableObject.CreateInstance<InputActionAsset>();
            var map = actions.AddActionMap("Grid");
            map.devices = new InputDevice[] { mouse };
            var action = map.AddAction("Point", InputActionType.Value, "<Mouse>/position");
            var reference = InputActionReference.Create(action);
            try
            {
                var settings = new SerializedObject(follower);
                settings.FindProperty("grid").objectReferenceValue = grid;
                settings.FindProperty("sceneCamera").objectReferenceValue = camera;
                settings.FindProperty("mouseAction").objectReferenceValue = reference;
                settings.ApplyModifiedPropertiesWithoutUndo();
                action.Enable();
                var cell = new Vector3Int(2, 0, 1);
                Vector3 center = grid.GetCellCenterWorld(cell);
                Vector2 screen = camera.WorldToScreenPoint(center);
                InputSystem.QueueStateEvent(mouse, new MouseState { position = screen });
                yield return null;
                Assert.That(reference.action.ReadValue<Vector2>(), Is.EqualTo(screen));
                Assert.That(cursor.TryCell(screen, out var hit) && hit == cell, Is.True);

                follower.SendMessage("FollowMouse");
                CheckPosition(building, center);
                Vector3 pickup = grid.GetCellCenterWorld(Vector3Int.zero);
                follower.SendMessage("FollowBuilding", pickup + Vector3.right * 5);
                CheckPosition(building, center + Vector3.right * 5);
                follower.SendMessage("FollowBuilding", pickup + Vector3.forward * 5);
                CheckPosition(building, center + Vector3.forward * 5);
                follower.SendMessage("FollowBuilding", pickup + new Vector3(5, 0, 5));
                CheckPosition(building, center + new Vector3(5, 0, 5));
            }
            finally
            {
                action.Disable();
                Object.DestroyImmediate(reference);
                Object.DestroyImmediate(actions);
                InputSystem.RemoveDevice(mouse);
                InputSystem.settings.editorInputBehaviorInPlayMode = settingsBefore;
                InputSystem.settings.backgroundBehavior = focusBefore;
            }
        }

        private static void CheckPosition(GameObject building, Vector3 expected)
        {
            var actual = building.transform.position;
            Assert.That(actual.x, Is.EqualTo(expected.x).Within(.002f));
            Assert.That(actual.z, Is.EqualTo(expected.z).Within(.002f));
        }
    }
}
#endif

#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Mirrorhold.Planning;
using Mirrorhold.BuildingDescriptions;
using TMPro;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Mirrorhold.E0.Tests
{
    public sealed class PlayableE0Tests
    {
        private E0CouncilDesk _desk;
        private Mouse _mouse;
        private Keyboard _keyboard;
        private InputSettings.EditorInputBehaviorInPlayMode _previousRouting;
        private InputSettings.BackgroundBehavior _previousFocus;
        private E0Session Session => _desk.Session;

        private string[] previousBindings;
        private string previousSaveDirectory, testSaveDirectory;
        private static string KeyPreference(E0Command command) => "Cardo.E0.Key." + command;

        [UnitySetUp]
        public IEnumerator OpenActualScene()
        {
            previousSaveDirectory = Environment.GetEnvironmentVariable("MIRRORHOLD_SAVE_DIRECTORY");
            testSaveDirectory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "mirrorhold-play-" + Guid.NewGuid().ToString("N"));
            Environment.SetEnvironmentVariable("MIRRORHOLD_SAVE_DIRECTORY", testSaveDirectory);
            DistrictSaveStore.ResumeRequested = false;
            var commands = (E0Command[])Enum.GetValues(typeof(E0Command));
            previousBindings = commands.Select(c => PlayerPrefs.HasKey(KeyPreference(c)) ? PlayerPrefs.GetString(KeyPreference(c)) : null).ToArray();
            foreach (var command in commands) PlayerPrefs.DeleteKey(KeyPreference(command));
            _previousRouting = InputSystem.settings.editorInputBehaviorInPlayMode;
            _previousFocus = InputSystem.settings.backgroundBehavior;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            _mouse = InputSystem.AddDevice<Mouse>();
            _keyboard = InputSystem.AddDevice<Keyboard>();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/E0.unity", new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            _desk = UnityEngine.Object.FindAnyObjectByType<E0CouncilDesk>();
            Assert.NotNull(_desk);
        }

        [TearDown]
        public void RemoveDevices()
        {
            Environment.SetEnvironmentVariable("MIRRORHOLD_SAVE_DIRECTORY", previousSaveDirectory);
            if (System.IO.Directory.Exists(testSaveDirectory)) System.IO.Directory.Delete(testSaveDirectory, true);
            DistrictSaveStore.ResumeRequested = false;
            Time.timeScale = 1f;
            foreach (E0Command command in Enum.GetValues(typeof(E0Command)))
            {
                string saved = previousBindings[(int)command];
                if (saved == null) PlayerPrefs.DeleteKey(KeyPreference(command));
                else PlayerPrefs.SetString(KeyPreference(command), saved);
            }
            InputSystem.RemoveDevice(_keyboard);
            InputSystem.RemoveDevice(_mouse);
            InputSystem.settings.editorInputBehaviorInPlayMode = _previousRouting;
            InputSystem.settings.backgroundBehavior = _previousFocus;
        }

        private Vector2 AtPlot(string id)
        {
            Vector3 world = _desk.District.Center(Session.Board.Find(id).Bounds) + Vector3.up * 1.5f;
            return _desk.PlanCamera.WorldToScreenPoint(world);
        }

        private static Vector2 AtButton(Button button)
        {
            var r = (RectTransform)button.transform;
            return RectTransformUtility.WorldToScreenPoint(null, r.TransformPoint(r.rect.center));
        }

        private IEnumerator Pointer(Vector2 pos, bool down)
        {
            InputSystem.QueueStateEvent(_mouse, new MouseState { position = pos }.WithButton(MouseButton.Left, down));
            yield return null;
            yield return null;
            Assert.That(Vector2.Distance(_mouse.position.ReadValue(), pos), Is.LessThan(1f), $"Virtual mouse position at {Screen.width} × {Screen.height}, focus {Application.isFocused}.");
            Assert.AreEqual(down, _mouse.leftButton.isPressed, "Queued button state reached the input device.");
        }

        private IEnumerator Click(Vector2 pos)
        {
            yield return Pointer(pos, false);
            yield return Pointer(pos, true);
            yield return Pointer(pos, false);
        }

        private IEnumerator KeyPress(params Key[] keys)
        {
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(keys));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            yield return null;
        }

        private static void AssertUprightStack(Camera camera, Transform gridRoot)
        {
            Assert.That(camera.transform.eulerAngles.x, Is.EqualTo(35f).Within(.1f));
            Assert.Greater(Vector3.Dot(camera.transform.right, gridRoot.right), .9999f,
                "East should run horizontally to the right of the screen.");
            Assert.Greater(Vector3.Dot(camera.transform.up, gridRoot.forward), 0f,
                "North should appear above south.");
        }

        private IEnumerator ReachFirstRewind()
        {
            yield return ReadApprovalRules();
            yield return TurnWarehouse();
            yield return ExchangeAndSubmit();
            yield return Await(() => Session.Step == TutorialStep.Review, 16, "The E0 survey opens.");
            yield return KeyPress(Key.LeftShift);
            yield return KeyPress(Key.LeftShift);
            yield return Click(AtButton(_desk.Hud.SubmitPlan));
            Assert.AreEqual(TutorialStep.Replanning,Session.Step);
            Assert.AreEqual(MapLayer.Outer,Session.Layer);
        }

        private Transform UpperMap => _desk.transform.Find("Surface plan");

        private Vector2 UpperCell(Vector2Int cell) =>
            _desk.PlanCamera.WorldToScreenPoint(UpperMap.TransformPoint(_desk.District.Center(cell)));

        private Vector2 UpperPlot(Plot plot) =>
            _desk.PlanCamera.WorldToScreenPoint(UpperMap.TransformPoint(_desk.District.Center(plot.Bounds)) + Vector3.up * .5f);

        [UnityTest]
        public IEnumerator SurfaceEditsFollowTheRaisedBoardAfterTheE0Incident()
        {
            yield return ReadApprovalRules();
            yield return TurnWarehouse();
            yield return ExchangeAndSubmit();
            yield return Await(() => Session.Step == TutorialStep.Review, 16, "E0 reaches its incident review.");
            var map = Session.Board.Layout;
            var warehouse = Session.Board.Find(map.warehouse);
            var market = Session.Board.Find(map.market);
            var incident = Session.IncidentCell;
            int originalTurns = warehouse.Turns;
            Assert.IsTrue(Session.Underground);
            Assert.IsFalse(Session.Rotate(warehouse.Id, 1, out _));

            yield return KeyPress(Key.LeftShift);
            yield return new WaitForSeconds(.55f);
            Assert.AreEqual(MapLayer.Separated, Session.Layer);
            yield return Click(UpperPlot(warehouse));
            Assert.AreEqual(warehouse.Id, _desk.Selected);
            yield return KeyPress(Key.Q);
            Assert.AreEqual(GridRotation.Normalize(originalTurns - 1), warehouse.Turns);
            var plot = ((Component)_desk.District.Building(warehouse.Id)).transform.parent;
            Assert.That(plot.position.y, Is.EqualTo(UpperMap.position.y).Within(.01f));
            var frame = UpperMap.Find("Selected plot");
            Assert.IsTrue(frame.gameObject.activeInHierarchy);
            Assert.That(frame.position.y, Is.EqualTo(UpperMap.position.y + .92f).Within(.01f));
            Assert.AreEqual(TutorialStep.Review, Session.Step);
            Assert.AreEqual(incident, Session.IncidentCell);
            Screenshot("review-upper-rotate.png", 2);

            yield return KeyPress(Key.LeftShift);
            Assert.AreEqual(MapLayer.Outer, Session.Layer);
            Assert.AreEqual(warehouse.Id, _desk.Selected, "A still-visible selected house should remain selected.");
            yield return KeyPress(Key.E);
            Assert.AreEqual(originalTurns, warehouse.Turns);
            var grip = Vector2Int.one;
            var original = warehouse.Origin;
            var open = new Vector2Int(6, 3);
            Assert.IsTrue(Session.Board.CanMove(warehouse.Id, open, out string reason), reason);
            yield return Pointer(UpperCell(original + grip), true);
            yield return Pointer(UpperCell(open + grip), true);
            yield return Pointer(UpperCell(open + grip), false);
            Assert.AreEqual(open, warehouse.Origin);
            Assert.IsNull(Session.Board.At(original + grip));

            yield return KeyPress(Key.LeftShift);
            yield return KeyPress(Key.LeftShift);
            yield return new WaitForSeconds(.55f);
            var road = new Vector2Int(5, 6);
            yield return Pointer(UpperCell(warehouse.Origin + grip), true);
            yield return Pointer(UpperCell(road), true);
            yield return Pointer(UpperCell(road), false);
            Assert.AreEqual(open, warehouse.Origin, "A drop over a road must leave the building where it was.");

            var marketSite = market.Origin;
            yield return Pointer(UpperCell(warehouse.Origin + grip), true);
            yield return Pointer(UpperCell(marketSite + grip), true);
            var preview = UpperMap.Find("Swap preview");
            Assert.NotNull(preview);
            Assert.That(preview.position.y, Is.EqualTo(UpperMap.position.y + .95f).Within(.02f));
            yield return Pointer(UpperCell(marketSite + grip), false);
            Assert.AreEqual(marketSite, warehouse.Origin);
            Assert.AreEqual(open, market.Origin);
            Assert.That(plot.position.y, Is.EqualTo(UpperMap.position.y).Within(.01f));
            Assert.AreEqual(incident, Session.IncidentCell);
            Assert.IsTrue(Session.ReadyToRewind);

            var inner = _desk.transform.Find("Underground survey");
            var below = _desk.PlanCamera.WorldToScreenPoint(inner.TransformPoint(_desk.District.Center(new Vector2Int(8, 3))));
            Assert.IsTrue(_desk.PlanCamera.pixelRect.Contains(below));
            Assert.IsFalse(_desk.Hud.BlocksMapPointer(below));
            Assert.IsNull(_desk.District.Pick(_desk.PlanCamera, below), "A lower-only area cannot select an upper house.");
            yield return Click(below);
            Assert.IsNull(_desk.Selected);
            yield return Click(AtButton(_desk.Hud.SubmitPlan));
            Assert.AreEqual(TutorialStep.Replanning, Session.Step);
            Assert.AreEqual(MapLayer.Outer, Session.Layer);
        }

        [UnityTest]
        public IEnumerator FreePlanningAcceptsRepeatedExchangesAfterAnInvalidDrop()
        {
            yield return ReachFirstRewind();
            var round = Session.Round;
            var workers = round.Board.Find(round.Sites.workers);
            var garden = round.Board.Find(round.Sites.garden);
            Vector2Int home = workers.Origin;
            Vector2Int gardenSite = garden.Origin;
            var instruction = SceneObject("Instruction").GetComponent<Text>();
            Assert.That(instruction.text, Does.Contain("Edits cost no points"));
            yield return Click(AtPlot(workers.Id));
            Assert.That(instruction.text, Does.Contain(round.NameOf(garden.Id)));

            IEnumerator DragTo(string id, Vector2 destination)
            {
                yield return Pointer(AtPlot(id), true);
                yield return Pointer(destination, true);
                yield return Pointer(destination, false);
            }

            yield return DragTo(workers.Id, AtPlot(garden.Id));
            Assert.AreEqual(gardenSite, workers.Origin);
            yield return Click(AtPlot(workers.Id));
            yield return Click(AtPlot(garden.Id));
            Assert.AreEqual(home, workers.Origin);

            yield return DragTo(workers.Id, AtPlot(round.Sites.reserve));
            Assert.AreEqual(home, workers.Origin);
            Assert.AreEqual(gardenSite, garden.Origin);
            var feedback = SceneObject("Operation hints").transform.Find("Controls").GetComponent<Text>();
            Assert.That(feedback.text, Does.Contain(round.NameOf(garden.Id)));

            yield return DragTo("homes-a", AtPlot(garden.Id));
            Assert.That(feedback.text, Does.Contain("turn in place"));
            yield return DragTo(workers.Id, AtPlot(garden.Id));
            Assert.AreEqual(gardenSite, workers.Origin);
            Assert.AreEqual(home, garden.Origin);
            Assert.AreEqual(TutorialStep.Replanning, Session.Step);
        }

        [UnityTest]
        public IEnumerator UpperFreightAndHousingCanBeEditedDuringFreePlanning()
        {
            yield return ReachFirstRewind();
            var round = Session.Round;
            yield return KeyPress(Key.LeftShift);
            yield return KeyPress(Key.LeftShift);
            yield return new WaitForSeconds(.55f);
            yield return Click(UpperCell(round.Sites.crossing.Cell));
            Assert.IsTrue(Session.InspectingDrivers);
            var cab = UpperMap.Find("F7 driver sight survey/Warehouse truck preview/Cab/Driver eye");
            Assert.Greater(cab.position.y, UpperMap.position.y);
            yield return Click(UpperPlot(round.Board.Find(round.Map.market)));
            yield return KeyPress(Key.E);
            Assert.IsFalse(round.Assessment.BlindMeeting);
            var sight = UpperMap.Find("F7 driver sight survey/Continuous driver sight");
            yield return Await(() => sight.gameObject.activeInHierarchy, 2, "The driver sight opens on the raised street.");
            Assert.Greater(sight.position.y, UpperMap.position.y);

            var workers = round.Board.Find(round.Sites.workers);
            var garden = round.Board.Find(round.Sites.garden);
            var oldHome = workers.Origin;
            var oldGarden = garden.Origin;
            yield return Click(UpperPlot(workers));
            yield return Click(UpperPlot(garden));
            Assert.AreEqual(oldGarden, workers.Origin);
            Assert.AreEqual(oldHome, garden.Origin);
            Assert.IsTrue(round.SchoolEscape);
            Assert.IsFalse(Session.Rotate(RewindPlan.JunctionId, -1, out _));
            Assert.AreEqual(0, round.ValveTurns);
            Screenshot("free-plan-upper-exchange.png", 2);
            yield return KeyPress(Key.LeftShift);
            Assert.AreEqual(MapLayer.Outer, Session.Layer);
            Assert.AreEqual(oldGarden, workers.Origin);
            yield return KeyPress(Key.LeftShift);
            Assert.IsFalse(Session.Rotate(workers.Id, 1, out _));
            yield return Click(_desk.PlanCamera.WorldToScreenPoint(_desk.District.Center(round.JunctionCell)));
            yield return KeyPress(Key.Q);
            Assert.IsTrue(round.BypassSelected);
        }

        [UnityTest]
        public IEnumerator F7SightStartsAtBothCabsAndReactsToTheMovingAwning()
        {
            Assert.IsFalse(Session.InspectDrivers());
            yield return ReachFirstRewind();
            var round = Session.Round;
            var surface = _desk.transform.Find("Surface plan");
            Assert.IsTrue(Session.FirstFreePlan);
            Assert.IsFalse(Session.InspectingDrivers);
            var crossing = _desk.District.Center(round.Sites.crossing.Cell);
            yield return Click(_desk.PlanCamera.WorldToScreenPoint(crossing));
            Assert.IsTrue(Session.InspectingDrivers, "Clicking the F7 road itself opens the survey.");
            Assert.IsNull(_desk.Selected, "Inspecting the road should leave the market for the player to discover.");
            var question = SceneObject("Instruction title").GetComponent<Text>();
            Assert.AreEqual("Can the drivers see each other before they reach the junction?", question.text);
            Assert.IsFalse(question.raycastTarget);
            Assert.IsEmpty(SceneObject("Instruction").GetComponent<Text>().text);
            var survey = surface.Find("F7 driver sight survey");
            var market = surface.Find("Market");
            var corner = market.Find("Market sightline awning");
            var edge = corner.Find("Obstructing canopy edge");
            var low = market.Find("Open market stall/Open counter top");
            Assert.Greater(corner.Find("High canvas roof").position.y, low.position.y + 2f);
            var a = survey.Find("Warehouse truck preview/Cab/Driver eye");
            var b = survey.Find("Factory truck preview/Cab/Driver eye");
            Vector3 a0 = a.position, b0 = b.position;
            var road = surface.GetComponentsInChildren<Transform>().First(node => node.name == "F7");
            var roadPose = new Pose(road.position, road.rotation);
            var solid = survey.Find("Continuous driver sight");
            var gold = survey.Find("Warehouse sight dashes");
            var blue = survey.Find("Factory sight dashes");
            Vector3 StartOf(Transform bar) => bar.position - bar.forward * bar.lossyScale.z * .5f;
            Vector3 EndOf(Transform bar) => bar.position + bar.forward * bar.lossyScale.z * .5f;
            void AssertBlocked()
            {
                Assert.IsTrue(edge.gameObject.activeInHierarchy && gold.gameObject.activeInHierarchy && blue.gameObject.activeInHierarchy);
                Assert.IsFalse(solid.gameObject.activeSelf);
                Assert.That(Vector3.Distance(StartOf(gold.GetChild(0)), a.position), Is.LessThan(.02f));
                Assert.That(Vector3.Distance(StartOf(blue.GetChild(0)), b.position), Is.LessThan(.02f));
                Transform Last(Transform line) => line.Cast<Transform>().Last(dash => dash.gameObject.activeSelf);
                var goldEnd = EndOf(Last(gold));
                var blueEnd = EndOf(Last(blue));
                Assert.Greater(Vector3.Distance(goldEnd, blueEnd), 2f);
                Assert.Less(Vector3.Dot(goldEnd - corner.position, a.position - b.position) *
                    Vector3.Dot(blueEnd - corner.position, a.position - b.position), 0f, "The two lines stop on opposite sides of the canopy.");
            }
            AssertBlocked();
            Screenshot("f7-blind.png", 2);
            yield return Click(AtPlot(round.Map.market));
            Assert.AreEqual(round.Map.market, _desk.Selected);
            Assert.IsFalse(surface.Find("Selected plot").gameObject.activeSelf);
            Assert.IsFalse(surface.Find("Tutorial plot").gameObject.activeSelf);
            var startRotation = market.rotation;
            var finalRotation = startRotation * Quaternion.Euler(0, 90f, 0);
            yield return KeyPress(Key.E);
            yield return Await(() => solid.gameObject.activeInHierarchy, 2, "The eye-to-eye line clears as the actual roof turns.");
            Assert.Less(Quaternion.Angle(startRotation, market.rotation), 89.5f, "Sight should clear during the turn.");
            Assert.IsFalse(edge.gameObject.activeSelf || gold.gameObject.activeSelf || blue.gameObject.activeSelf);
            Assert.AreEqual(new Vector2Int(6,10), round.Awning);
            Assert.IsFalse(Session.ShowDriverQuestion);
            Assert.Less(Vector3.Distance(StartOf(solid), a0), .02f);
            Assert.Less(Vector3.Distance(EndOf(solid), b0), .02f);
            Assert.AreEqual(a0, a.position);
            Assert.AreEqual(b0, b.position);
            Assert.AreEqual(roadPose.position, road.position);
            Assert.AreEqual(roadPose.rotation, road.rotation);
            yield return Await(() => Quaternion.Angle(finalRotation, market.rotation) < .1f, 2, "The turn reaches its G4 pose.");
            Screenshot("f7-clear.png", 2);
            yield return KeyPress(Key.Q);
            yield return Await(() => edge.gameObject.activeInHierarchy, 2, "Turning back breaks the line again.");
            yield return Await(() => Quaternion.Angle(startRotation, market.rotation) < .1f, 2, "The awning is back at G6.");
            AssertBlocked();
            yield return Click(AtPlot(round.Sites.workers));
            Assert.IsFalse(survey.gameObject.activeSelf || edge.gameObject.activeSelf);
            Assert.IsTrue(low.gameObject.activeInHierarchy && corner.gameObject.activeInHierarchy);
            yield return Click(AtPlot(round.Map.market));
            Assert.IsTrue(Session.InspectingDrivers);
            Assert.IsFalse(Session.ShowDriverQuestion, "The first-time prompt should only appear once.");
            yield return KeyPress(Key.LeftShift);
            Assert.IsFalse(Session.InspectingDrivers || survey.gameObject.activeSelf);
        }

        [UnityTest]
        public IEnumerator RewindFromTheRealDeskAndReachThePublishedSafeEnding()
        {
            yield return ReachFirstRewind();
            var r = Session.Round;
            Assert.IsNotNull(r);
            Assert.AreEqual(RewindEnding.E1Collision,r.Assessment.Ending);
            yield return Click(AtPlot(r.Map.market));
            Assert.IsTrue(Session.InspectingDrivers && Session.ShowDriverQuestion, "The market is also an entry point.");
            yield return KeyPress(Key.E);
            yield return Click(AtPlot(r.Sites.factory));
            yield return KeyPress(Key.Q);
            yield return Click(AtPlot(r.Sites.workers));
            yield return Click(AtPlot(r.Sites.garden));
            Assert.IsTrue(r.SchoolEscape,"Housing must physically reach the school path.");
            yield return KeyPress(Key.LeftShift);
            yield return Click(_desk.PlanCamera.WorldToScreenPoint(_desk.District.Center(r.JunctionCell)));
            Assert.AreEqual(RewindPlan.JunctionId,_desk.Selected);
            yield return KeyPress(Key.Q);
            Assert.IsTrue(r.SupplySafe);
            Screenshot("rewind-water.png",2);
            yield return KeyPress(Key.LeftShift);
            yield return new WaitForSeconds(.55f);
            Assert.AreEqual(MapLayer.Separated, Session.Layer);
            AssertUprightStack(_desk.PlanCamera, _desk.transform.Find("Surface plan"));
            Screenshot("rewind-upright-stack.png",2);
            yield return KeyPress(Key.LeftShift);
            yield return Click(AtButton(SceneObject("Approval criteria").GetComponent<Button>()));
            yield return new WaitForSeconds(.4f);
            var drawer = SceneObject("Approval drawer").transform;
            for(int i=0; i<4; i++)
                Assert.AreEqual(new[] {"70/100","100/100","60/100","75/100"}[i],
                    drawer.Find("Review/Criterion "+(i+1)+"/Result").GetComponent<Text>().text);
            Screenshot("rewind-assessment.png",2);
            yield return Click(AtButton(SceneObject("Approval criteria").GetComponent<Button>()));
            yield return new WaitForSeconds(.4f);
            yield return Click(AtButton(_desk.Hud.SubmitPlan));
            Assert.AreEqual(TutorialStep.EndingPreview,Session.Step);
            Assert.AreEqual(RewindEnding.E4Safe,Session.Submitted.Ending);
            Assert.IsFalse(Session.Submit(out _) || Session.ChangeLayer());
            yield return Await(() => Session.Step == TutorialStep.EndingReview,8,"The safe preview releases the desk.");
            Assert.IsTrue(_desk.Hud.NotebookOpen);
            Assert.NotNull(GameObject.Find("Park at the former works"));
            Assert.That(SceneObject("Entry text").GetComponent<Text>().text,Does.Contain("studio"));
            Screenshot("rewind-safe.png",2);
            yield return Click(AtButton(_desk.Hud.SubmitPlan));
            Assert.AreEqual(TutorialStep.Replanning,Session.Step);
            Assert.AreEqual(RewindEnding.E1Collision,Session.Round.Assessment.Ending);
            Assert.IsFalse(Session.Round.Signed);
            yield return Click(AtPlot(Session.Round.Map.market));
            Assert.IsFalse(Session.FirstFreePlan || Session.InspectingDrivers || Session.ShowDriverQuestion);
        }

        [UnityTest]
        public IEnumerator CollisionFactoryAndSignedYardUseTheSameDeskAndPermit()
        {
            yield return ReachFirstRewind();
            IEnumerator Preview(RewindEnding expected)
            {
                yield return Click(AtButton(_desk.Hud.SubmitPlan));
                Assert.AreEqual(expected, Session.Submitted.Ending);
                Assert.AreEqual(TutorialStep.EndingPreview,Session.Step);
                yield return new WaitForSeconds(3f);
                string evidence = expected == RewindEnding.E1Collision ? "Wreckage at F7" :
                    expected == RewindEnding.E2Factory ? "Factory crater" : "Signed yard remains";
                Assert.NotNull(GameObject.Find(evidence));
                Screenshot("preview-" + expected + ".png", 2);
                yield return Await(() => Session.Step == TutorialStep.EndingReview,6,"The ending returns to the survey.");
                Assert.IsTrue(_desk.Hud.NotebookOpen);
                Assert.That(SceneObject("Entry text").GetComponent<Text>().text, Does.Contain("studio"));
                Assert.AreEqual(expected, Session.Memories[Session.Memories.Count-1].ending);
                yield return Click(AtButton(_desk.Hud.SubmitPlan));
                Assert.AreEqual(TutorialStep.Replanning,Session.Step);
            }
            yield return Preview(RewindEnding.E1Collision);
            yield return Click(AtPlot(Session.Round.Map.market));
            yield return KeyPress(Key.E);
            yield return Preview(RewindEnding.E2Factory);
            var sites = Session.Round.Sites;
            // Drag the store to the actual yard. Confirm on the form, then revoke by moving it home.
            var from = AtPlot(sites.reserve);
            var to = AtPlot(sites.enclosure);
            yield return Pointer(from,true);
            yield return Pointer((from+to)*.5f,true);
            yield return Pointer(to,true);
            yield return Pointer(to,false);
            Assert.IsTrue(Session.Round.StoreInYard);
            yield return Click(AtButton(SceneObject("Sign yard transfer").GetComponent<Button>()));
            Assert.IsTrue(Session.Round.Signed);
            yield return Click(AtPlot(sites.reserve));
            yield return Click(AtPlot(sites.enclosure));
            Assert.IsFalse(Session.Round.Signed);
            yield return Click(AtPlot(sites.reserve));
            yield return Click(AtPlot(sites.enclosure));
            yield return Click(AtButton(SceneObject("Sign yard transfer").GetComponent<Button>()));
            yield return Click(AtPlot(sites.factory));
            yield return KeyPress(Key.E);
            Assert.AreEqual(2,Session.Round.Assessment.PassCount);
            yield return Click(AtButton(_desk.Hud.SubmitPlan));
            Assert.AreEqual(TutorialStep.Replanning,Session.Step);
            Assert.IsTrue(Session.Round.Signed);
            yield return KeyPress(Key.Q);
            yield return Preview(RewindEnding.E3Sacrifice);
        }

        [UnityTest]
        public IEnumerator LayerPrefabCyclesOnAnotherMapAndRestoresItsCamera()
        {
            var asset = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Planning/MapLayerView.prefab");
            var view = UnityEngine.Object.Instantiate(asset).GetComponent<MapLayerView>();
            var hint = new GameObject("Standalone layer instruction", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            var outer = GameObject.CreatePrimitive(PrimitiveType.Cube).transform;
            var inner = GameObject.CreatePrimitive(PrimitiveType.Cube).transform;
            var camera = new GameObject("Other map camera").AddComponent<Camera>();
            camera.enabled = false;
            camera.orthographic = true;
            camera.transform.SetPositionAndRotation(new Vector3(15, 25, -16), Quaternion.Euler(45, 15, 0));
            camera.orthographicSize = 7;
            Vector3 home = camera.transform.position;
            outer.position = new Vector3(14, 2, 5);
            inner.position = new Vector3(14, -1, 5);
            outer.localScale = inner.localScale = new Vector3(9, 1, 6);
            outer.rotation = inner.rotation = Quaternion.Euler(0, 32, 0);
            try
            {
                var fields = new UnityEditor.SerializedObject(view);
                fields.FindProperty("outerRoot").objectReferenceValue = outer;
                fields.FindProperty("innerRoot").objectReferenceValue = inner;
                fields.FindProperty("mapCamera").objectReferenceValue = camera;
                fields.FindProperty("instruction").objectReferenceValue = hint;
                fields.ApplyModifiedPropertiesWithoutUndo();
                yield return null;
                Assert.That(hint.text, Does.Contain("inner layer"));
                Assert.IsFalse(hint.raycastTarget);
                yield return KeyPress(Key.LeftShift);
                Assert.AreEqual(MapLayer.Inner, view.Mode);
                yield return KeyPress(Key.LeftCtrl, Key.LeftShift, Key.Equals);
                Assert.AreEqual(MapLayer.Inner, view.Mode);
                InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.RightShift));
                yield return new WaitForSeconds(.55f);
                Assert.AreEqual(MapLayer.Separated, view.Mode, "Holding Shift only advances once.");
                Assert.Greater(camera.WorldToViewportPoint(outer.position).y, camera.WorldToViewportPoint(inner.position).y);
                Assert.IsTrue(outer.gameObject.activeSelf && inner.gameObject.activeSelf);
                AssertUprightStack(camera, outer);
                InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
                yield return null;
                yield return KeyPress(Key.LeftShift);
                Assert.AreEqual(MapLayer.Outer, view.Mode);
                Assert.AreEqual(new Vector3(14, 2, 5), outer.position);
                Assert.AreEqual(new Vector3(14, -1, 5), inner.position);
                Assert.AreEqual(home, camera.transform.position);
                Assert.AreEqual(7f, camera.orthographicSize);
            }
            finally
            {
                UnityEngine.Object.Destroy(view.gameObject);
                UnityEngine.Object.Destroy(hint.gameObject);
                UnityEngine.Object.Destroy(camera.gameObject);
                UnityEngine.Object.Destroy(outer.gameObject);
                UnityEngine.Object.Destroy(inner.gameObject);
            }
        }

        private IEnumerator ReadApprovalRules()
        {
            var tab = SceneObject("Approval criteria").GetComponent<Button>();
            yield return Click(AtButton(tab));
            yield return Await(() => Session.Step == TutorialStep.ReadCriteria, 3, "The opened sidebar explains all four rules.");
            yield return Click(AtButton(tab));
            var drawer = SceneObject("Approval drawer");
            yield return Await(() => !drawer.activeSelf, 3, "The sidebar can be put away.");
            Assert.AreEqual(TutorialStep.VehicleEntrances, Session.Step);
            Assert.That(SceneObject("Instruction").GetComponent<Text>().text, Does.Contain("adjacent road"));
            yield return Click(AtPlot(Session.Board.Layout.warehouse));
            Assert.AreEqual(TutorialStep.RotateWarehouse, Session.Step);
        }

        private IEnumerator TurnWarehouse()
        {
            yield return Click(AtPlot(Session.Board.Layout.warehouse));
            yield return KeyPress(Key.E);
            Assert.AreEqual(TutorialStep.ExchangeMarket, Session.Step);
        }

        private IEnumerator ExchangeAndSubmit()
        {
            yield return Click(AtPlot(Session.Board.Layout.market));
            yield return Click(AtPlot(Session.Board.Layout.exchangePlot));
            yield return Click(AtButton(_desk.Hud.SubmitPlan));
            Assert.AreEqual(TutorialStep.TrafficPreview, Session.Step);
        }

        private void Screenshot(string filename, int scale = 1)
        {
            string dir = Environment.GetEnvironmentVariable("MIRRORHOLD_E0_CAPTURES");
            if (string.IsNullOrEmpty(dir))
                return;
            // A batch Game view has no presented back buffer. Render its camera and actual HUD to a target.
            Camera live = _desk.PlanCamera;
            var capture = new GameObject("E0 frame capture").AddComponent<Camera>();
            var overlay = _desk.GetComponentInChildren<Canvas>();
            var frame = RenderTexture.GetTemporary(Screen.width * scale, Screen.height * scale, 24, RenderTextureFormat.ARGB32);
            RenderTexture mapImage = null;
            UnityEngine.UI.RawImage backdrop = null;
            RenderTexture previous = RenderTexture.active;
            var pixels = new Texture2D(frame.width, frame.height, TextureFormat.RGB24, false);
            try
            {
                capture.CopyFrom(live);
                capture.enabled = false;
                capture.rect = new Rect(0, 0, 1, 1);
                capture.targetTexture = frame;
                capture.aspect = (float)frame.width / frame.height;
                capture.transform.rotation = live.transform.rotation;
                capture.transform.position = live.transform.position;
                if (live.orthographic)
                {
                    capture.orthographicSize = live.orthographicSize / live.rect.height;
                    float shift = (1f - 2f * live.rect.center.y) * capture.orthographicSize;
                    capture.transform.position += live.transform.up * shift;
                }
                else
                {
                    // Draw the perspective map into its real sub-viewport first. Compose the
                    // screen-space HUD at full resolution, independent of the map lens.
                    Matrix4x4 viewport = Matrix4x4.identity;
                    viewport.m00 = live.rect.width;
                    viewport.m11 = live.rect.height;
                    viewport.m03 = 2f * live.rect.center.x - 1f;
                    viewport.m13 = 2f * live.rect.center.y - 1f;
                    capture.projectionMatrix = viewport * live.projectionMatrix;
                    mapImage = RenderTexture.GetTemporary(frame.descriptor);
                    RenderPipeline.SubmitRenderRequest(capture, new RenderPipeline.StandardRequest { destination = mapImage });
                    capture.ResetProjectionMatrix();
                    backdrop = new GameObject("Captured map", typeof(RectTransform), typeof(UnityEngine.UI.RawImage))
                        .GetComponent<UnityEngine.UI.RawImage>();
                    backdrop.texture = mapImage;
                    backdrop.raycastTarget = false;
                    var rect = backdrop.rectTransform;
                    rect.SetParent(overlay.transform, false);
                    rect.SetAsFirstSibling();
                    rect.anchorMin = Vector2.zero;
                    rect.anchorMax = Vector2.one;
                    rect.offsetMin = rect.offsetMax = Vector2.zero;
                }
                overlay.renderMode = RenderMode.ScreenSpaceCamera;
                overlay.worldCamera = capture;
                overlay.planeDistance = 1;
                Canvas.ForceUpdateCanvases();
                RenderPipeline.SubmitRenderRequest(capture, new RenderPipeline.StandardRequest { destination = frame });
                RenderTexture.active = frame;
                pixels.ReadPixels(new Rect(0, 0, frame.width, frame.height), 0, 0);
                pixels.Apply();
                File.WriteAllBytes(Path.Combine(dir, filename), pixels.EncodeToPNG());
            }
            finally
            {
                if (backdrop)
                {
                    backdrop.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(backdrop.gameObject);
                }
                if (mapImage) RenderTexture.ReleaseTemporary(mapImage);
                overlay.renderMode = RenderMode.ScreenSpaceOverlay;
                overlay.worldCamera = null;
                Canvas.ForceUpdateCanvases();
                RenderTexture.active = previous;
                capture.targetTexture = null;
                RenderTexture.ReleaseTemporary(frame);
                UnityEngine.Object.Destroy(pixels);
                UnityEngine.Object.Destroy(capture.gameObject);
            }
        }

        [UnityTest]
        public IEnumerator IndustrialLandmarksStayOnTheSurfaceAndClearPlayableCells()
        {
            var group = _desk.District.transform.Find("Surface plan/E0SurfaceLandmarks");
            Assert.NotNull(group);
            var planting = group.Find("E0DryTreePlanting");
            var industrial = group.Cast<Transform>().Where(child => child != planting).ToArray();
            Assert.AreEqual(4, industrial.Length);
            Assert.IsEmpty(group.GetComponentsInChildren<Collider>(true));
            var board = Session.Board;
            var grid = UnityEngine.Object.FindAnyObjectByType<Grid>();
            foreach (Transform prop in industrial)
            {
                foreach (var renderer in prop.GetComponentsInChildren<MeshRenderer>())
                {
                    var bounds = renderer.bounds;
                    var first = grid.WorldToCell(bounds.min);
                    var last = grid.WorldToCell(bounds.max);
                    for (int x = first.x; x <= last.x; x++)
                        for (int z = first.z; z <= last.z; z++)
                        {
                            var cell = new Vector2Int(x,z);
                            Assert.IsTrue(board.Extent.Contains(cell), prop.name);
                            Assert.IsNull(board.At(cell), prop.name);
                            Assert.AreEqual(Street.None, board.StreetAt(cell), prop.name);
                        }
                    foreach (var mat in renderer.sharedMaterials)
                        Assert.That(mat.GetTexture("_BaseMap")?.name, Is.EqualTo("DistrictIndustrialPalette"), prop.name);
                }
            }
            Screenshot("E0-industrial-landmarks.png", 2);
            _desk.District.Layers.Show(MapLayer.Inner);
            Assert.IsFalse(group.gameObject.activeInHierarchy);
            _desk.District.Layers.Show(MapLayer.Separated);
            Assert.IsTrue(group.gameObject.activeInHierarchy);
            _desk.District.Layers.Show(MapLayer.Outer);
            yield return null;
        }

        [UnityTest]
        public IEnumerator DryTreesUseBothModelsAndLeaveRoadsAndBuildingTurnsClear()
        {
            var planting = _desk.District.transform.Find("Surface plan/E0SurfaceLandmarks/E0DryTreePlanting");
            Assert.NotNull(planting);
            Assert.IsEmpty(planting.GetComponentsInChildren<Collider>(true));
            var trees = planting.GetComponentsInChildren<MeshRenderer>();
            var grid = UnityEngine.Object.FindAnyObjectByType<Grid>();
            var board = Session.Board;
            const string sourceFolder = "Assets/Palmov Island/Low Poly Atmospheric Locations Pack/Prefabs/Trees/Dry trees/";
            var originalMeshes = new[] { "dry tree", "dry tree 2" }.Select(name =>
                UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(sourceFolder + name + ".prefab")
                    .GetComponent<MeshFilter>().sharedMesh);
            CollectionAssert.AreEquivalent(originalMeshes, trees.Select(r => r.GetComponent<MeshFilter>().sharedMesh).Distinct());

            for (int i = 0; i < trees.Length; i++)
            {
                var tree = trees[i];
                Assert.That(tree.sharedMaterial.GetTexture("_BaseMap")?.name, Is.EqualTo("DistrictDryBark"));
                Assert.That(tree.bounds.min.y, Is.EqualTo(-.025f).Within(.08f), tree.name);
                for (int j = 0; j < i; j++)
                    Assert.That(Vector3.Distance(tree.transform.position, trees[j].transform.position), Is.GreaterThan(4f));
                var min = grid.WorldToCell(tree.bounds.min);
                var max = grid.WorldToCell(tree.bounds.max);
                for (int x = min.x; x <= max.x; x++)
                    for (int z = min.z; z <= max.z; z++)
                    {
                        var cell = new Vector2Int(x,z);
                        Assert.IsTrue(board.Extent.Contains(cell), tree.name);
                        Assert.AreEqual(Street.None, board.StreetAt(cell), tree.name);
                        Assert.IsNull(board.At(cell), tree.name);
                        foreach (var parcel in board.Plots)
                        {
                            var turned = new RectInt(parcel.Origin, new Vector2Int(parcel.Bounds.height, parcel.Bounds.width));
                            Assert.IsFalse(turned.Contains(cell), parcel.Id + " needs room to turn");
                            if (parcel.HasEntrance) Assert.AreNotEqual(parcel.Approach, cell);
                        }
                    }
            }
            Screenshot("E0-dry-trees.png", 2);
            _desk.District.Layers.Show(MapLayer.Inner);
            Assert.IsFalse(planting.gameObject.activeInHierarchy);
            _desk.District.Layers.Show(MapLayer.Separated);
            Assert.IsTrue(planting.gameObject.activeInHierarchy);
            _desk.District.Layers.Show(MapLayer.Outer);
            yield return null;
        }

        [UnityTest]
        public IEnumerator LaunchGroundCoversTheDistrictAtStreetGrade()
        {
            var ground = _desk.District.transform.Find("Surface plan/E0LaunchGround");
            Assert.NotNull(ground);
            var cover = ground.Find(E0DistrictView.GroundCoverName);
            Assert.NotNull(cover);
            Assert.IsEmpty(ground.GetComponentsInChildren<Collider>(true));
            var source = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Palmov Island/Low Poly Atmospheric Locations Pack/Prefabs/Lands/land space shuttle launch.prefab");
            var material = source.GetComponent<MeshRenderer>().sharedMaterial;
            Assert.AreSame(material, ground.GetComponent<MeshRenderer>().sharedMaterial);
            Assert.AreSame(material, cover.GetComponent<MeshRenderer>().sharedMaterial);
            Assert.That(material.GetTexture("_BaseMap")?.name, Is.EqualTo("texture main"));
            // Probe the actual imported faces without involving the gameplay picking plane.
            var terrainMesh = ground.gameObject.AddComponent<MeshCollider>();
            var coverMesh = cover.gameObject.AddComponent<MeshCollider>();
            try
            {
                terrainMesh.sharedMesh = ground.GetComponent<MeshFilter>().sharedMesh;
                coverMesh.sharedMesh = cover.GetComponent<MeshFilter>().sharedMesh;
                Physics.SyncTransforms();
                foreach (var cell in Session.Board.Extent.allPositionsWithin)
                {
                    var ray = new Ray(_desk.District.Center(cell) + new Vector3(.37f,12,-.61f),Vector3.down);
                    bool overSite = cell == Session.Board.Layout.roadFailure.Cell;
                    bool hitGround = terrainMesh.Raycast(ray,out var groundHit,20);
                    bool hitCover = coverMesh.Raycast(ray,out var coverHit,20);
                    Assert.AreEqual(!overSite,hitGround,cell.ToString());
                    Assert.AreEqual(overSite,hitCover,cell.ToString());
                    Assert.That((hitCover ? coverHit : groundHit).point.y,Is.EqualTo(-.025f).Within(.01f),cell.ToString());
                }
            }
            finally
            {
                UnityEngine.Object.Destroy(terrainMesh);
                UnityEngine.Object.Destroy(coverMesh);
            }
            yield return null;
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MIRRORHOLD_E0_CAPTURES")))
            {
                yield return new WaitForSecondsRealtime(1f);
                Screenshot("E0-launch-ground.png",2);
            }
        }

        [UnityTest]
        public IEnumerator ProjectGridInputAndHiddenLayerAreWired()
        {
            Grid grid = UnityEngine.Object.FindAnyObjectByType<Grid>();
            Assert.AreEqual(new Vector3(10, 0, 10), grid.cellSize);
            foreach (Plot p in Session.Board.Plots)
            {
                foreach (Vector2Int c in p.Bounds.allPositionsWithin)
                    Assert.AreEqual(new Vector3Int(c.x, 0, c.y), grid.WorldToCell(_desk.District.Center(c)));
            }

            var input = (InputSystemUIInputModule)EventSystem.current.currentInputModule;
            Assert.AreEqual("Point", input.point.action.name);
            Assert.AreEqual("Click", input.leftClick.action.name);
            Assert.IsFalse(_desk.transform.Find("Underground survey").gameObject.activeSelf);
            yield return KeyPress(Key.LeftShift);
            Assert.IsFalse(Session.Underground);
            Screenshot("surface.png", 2);
            yield return null;
        }

        [UnityTest]
        public IEnumerator MouseKeyboardAndButtonsCompleteTheIncidentAndReplay()
        {
            E0Layout map = Session.Board.Layout;
            yield return ReadApprovalRules();
            yield return Click(AtPlot(map.warehouse));
            Assert.AreEqual(map.warehouse, _desk.Selected, "Actual camera picking must select the warehouse.");
            yield return KeyPress(Key.E);
            Assert.AreEqual(TutorialStep.ExchangeMarket, Session.Step);
            Assert.AreEqual(2, Session.Approval.Count);
            Vector2Int start = Session.Board.Find(map.market).Origin;
            yield return Pointer(AtPlot(map.market), true);
            yield return Pointer(AtPlot(map.garage), true);
            yield return Pointer(AtPlot(map.garage), false);
            Assert.AreEqual(start, Session.Board.Find(map.market).Origin);
            yield return Pointer(AtPlot(map.market), true);
            yield return Pointer(AtPlot(map.exchangePlot), true);
            Assert.IsNotNull(GameObject.Find("Swap preview"), "A valid destination uses the team's ghost material.");
            var market = (Component)_desk.District.Building(map.market);
            Assert.That(market.transform.parent.position.y, Is.GreaterThan(0f), "The building is lifted while dragging.");
            Assert.That(market.GetComponent<MeshRenderer>().sharedMaterials[0].name, Does.Contain("Transparent"));
            Assert.AreEqual(start, Session.Board.Find(map.market).Origin, "Drag previews never mutate occupancy.");
            Screenshot("swap-preview.png");
            yield return Pointer(AtPlot(map.exchangePlot), false);
            Assert.AreEqual(TutorialStep.Submit, Session.Step);
            Assert.AreEqual(3, Session.Approval.Count);
            Assert.IsFalse(Session.Approval.Drainage);
            Assert.IsTrue(PlanReview.SightlineClear(Session.Board));
            Screenshot("approved.png");
            yield return Click(AtButton(_desk.Hud.SubmitPlan));
            Assert.AreEqual(TutorialStep.TrafficPreview, Session.Step);
            Assert.IsNull(Session.IncidentCell);
            float deadline = Time.realtimeSinceStartup + 15f;
            while (Session.Step == TutorialStep.TrafficPreview && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.AreEqual(TutorialStep.Incident, Session.Step);
            Assert.AreEqual(new Vector2Int(10, 5), Session.IncidentCell);
            Assert.AreEqual(MapLayer.Outer, Session.Layer);
            var prompt = SceneObject("Instruction").GetComponent<Text>();
            yield return KeyPress(Key.RightShift);
            Assert.AreEqual(MapLayer.Outer, Session.Layer, "The film cannot be skipped by a layer press.");
            yield return Await(() => Session.Step == TutorialStep.Review, 9, "Automatic underground reveal");
            Assert.That(prompt.text, Does.Contain("Shift"));
            Assert.IsTrue(Session.Underground);
            Assert.IsTrue(_desk.transform.Find("Underground survey").gameObject.activeSelf);
            Assert.IsFalse(_desk.transform.Find("Surface plan").gameObject.activeSelf);
            Screenshot("underground.png", 2);
            yield return KeyPress(Key.LeftCtrl, Key.LeftShift, Key.Equals);
            Assert.IsTrue(Session.Underground, "Typing a plus sign on the number row must not switch layers.");
            Assert.That(prompt.text, Does.Contain("lift the surface"));
            var cameraRotation = _desk.PlanCamera.transform.rotation;
            var cameraPosition = _desk.PlanCamera.transform.position;
            float singleSize = _desk.PlanCamera.orthographicSize;
            yield return KeyPress(Key.LeftShift);
            Assert.AreEqual(MapLayer.Separated, Session.Layer);
            Assert.IsFalse(_desk.Hud.Secondary.gameObject.activeSelf);
            yield return new WaitForSeconds(.5f);
            Transform outer = _desk.transform.Find("Surface plan");
            Transform inner = _desk.transform.Find("Underground survey");
            Assert.IsTrue(outer.gameObject.activeInHierarchy && inner.gameObject.activeInHierarchy);
            var camera = _desk.PlanCamera;
            Assert.IsFalse(camera.orthographic);
            Assert.AreEqual(Vector3.zero, inner.position, "The underground map stays on its original grid.");
            Assert.AreEqual(0f, outer.position.x);
            Assert.AreEqual(0f, outer.position.z);
            Assert.Greater(outer.position.y - inner.position.y, Session.Board.Extent.height * 10f * .45f,
                "The open stack should lift the street by about half a map depth.");
            Vector3 front = camera.WorldToViewportPoint(outer.TransformPoint(new Vector3(90, 0, 0)));
            Vector3 back = camera.WorldToViewportPoint(inner.TransformPoint(new Vector3(90, 0, 140)));
            Assert.Less(front.y, back.y, "The two levels overlap in projection.");
            float left = 1f, right = 0f;
            foreach (float x in new[] { 0f, 180f })
                foreach (float z in new[] { 0f, 140f })
                    foreach (var layer in new[] { outer, inner })
                    {
                        var uv = camera.WorldToViewportPoint(layer.TransformPoint(new Vector3(x, 0, z)));
                        Assert.That(uv.x, Is.InRange(.005f, .995f));
                        Assert.That(uv.y, Is.InRange(.005f, .995f));
                        left = Mathf.Min(left, uv.x);
                        right = Mathf.Max(right, uv.x);
                    }
            Assert.Greater(right - left, .65f, "The stack should fill most of the Game view width at the tested aspect.");
            Assert.That(prompt.text, Does.Contain("return to the outer layer"));
            foreach (var mesh in _desk.District.GetComponentsInChildren<MeshRenderer>())
            {
                if (mesh.enabled && !mesh.GetComponentInParent<Canvas>())
                    Assert.IsTrue(mesh.transform.IsChildOf(outer) || mesh.transform.IsChildOf(inner), mesh.name + " would stay between the layers.");
            }
            Assert.NotNull(outer.Find("Map coordinates/R"));
            Assert.NotNull(inner.Find("Map coordinates/R"));
            var print = inner.Find("Map coordinates/R").GetComponent<MeshRenderer>().sharedMaterial;
            Assert.AreEqual("Mirrorhold/Survey Lettering", print.shader.name);
            Assert.NotNull(print.mainTexture);
            var backing = UnityEngine.Object.FindAnyObjectByType<Grid>().transform.parent.Find("Plane");
            Assert.IsTrue(backing.GetComponent<MeshRenderer>().forceRenderingOff);
            Assert.IsTrue(backing.GetComponent<MeshCollider>().enabled);
            AssertUprightStack(camera, outer);
            Screenshot("separated.png", 2);
            float fullStackFov = camera.fieldOfView;
            yield return KeyPress(Key.LeftCtrl, Key.Equals);
            Assert.Less(camera.fieldOfView, fullStackFov);
            Assert.AreEqual(MapLayer.Separated, Session.Layer);
            yield return KeyPress(Key.RightCtrl, Key.Minus);
            Assert.That(camera.fieldOfView, Is.EqualTo(fullStackFov).Within(.01f));
            yield return KeyPress(Key.RightShift);
            Assert.AreEqual(MapLayer.Outer, Session.Layer);
            Assert.IsFalse(inner.gameObject.activeSelf);
            Assert.IsTrue(backing.GetComponent<MeshRenderer>().forceRenderingOff, "The pick plane cannot cover the sunken road.");
            var groundCover = outer.Find("E0LaunchGround/" + E0DistrictView.GroundCoverName);
            Assert.IsFalse(groundCover.gameObject.activeSelf, "The landscape leaves the sunken road exposed.");
            Assert.AreEqual(Vector3.zero, outer.localPosition);
            Assert.AreEqual(Vector3.zero, inner.localPosition);
            Assert.IsTrue(camera.orthographic);
            Assert.Less(Quaternion.Angle(cameraRotation, camera.transform.rotation), .01f);
            Assert.That((_desk.PlanCamera.transform.position - cameraPosition).magnitude, Is.LessThan(.01f));
            Assert.That(_desk.PlanCamera.orthographicSize, Is.EqualTo(singleSize).Within(.01f));
            Assert.IsTrue(Session.LayerLessonComplete);
            yield return Click(AtButton(_desk.Hud.Secondary));
            Assert.IsFalse(Session.Underground);
            Assert.AreEqual(TutorialStep.OpenCriteria, Session.Step);
            Assert.AreEqual(1, Session.Approval.Count);
            Assert.AreEqual(start, Session.Board.Find(map.market).Origin);
            Assert.IsNull(Session.IncidentCell);
            Assert.IsFalse(backing.GetComponent<MeshRenderer>().forceRenderingOff);
            Assert.IsTrue(groundCover.gameObject.activeInHierarchy, "Replay restores the original terrain surface.");
            Assert.IsNull(GameObject.Find("Fractured carriageway"));
            yield return ReadApprovalRules();
            yield return Click(AtPlot(map.warehouse));
            Assert.AreEqual(map.warehouse, _desk.Selected);
        }

        [UnityTest]
        public IEnumerator UndergroundEchoLeavesAStreetAndContinueRestoresTheActualPlan()
        {
            yield return ReachFirstRewind();
            var round = Session.Round;
            yield return Click(AtPlot(round.Map.market));
            yield return KeyPress(Key.E);
            yield return Click(AtPlot(round.Sites.factory));
            yield return KeyPress(Key.Q);
            yield return Click(AtPlot(round.Sites.workers));
            yield return KeyPress(Key.E);
            yield return KeyPress(Key.E);
            Assert.AreEqual(RewindEnding.UndergroundEcho, round.Assessment.Ending);
            yield return KeyPress(Key.LeftShift);
            yield return KeyPress(Key.LeftShift);
            yield return new WaitForSeconds(.55f);
            yield return Click(AtButton(SceneObject("Open notebook").GetComponent<Button>()));
            Assert.IsTrue(_desk.Hud.NotebookOpen);
            yield return Click(AtButton(SceneObject("Save notebook").GetComponent<Button>()));
            Assert.AreEqual("Notebook saved", SceneObject("Save notebook").GetComponentInChildren<Text>().text);
            yield return KeyPress(Key.Escape);
            yield return Click(AtButton(ButtonCalling("QuitToMenu")));
            yield return AwaitScene("Menu", 8);
            var resume = GameObject.Find("Continue notebook")?.GetComponent<Button>();
            Assert.NotNull(resume, "Continue must be reachable in the real Menu scene.");
            Assert.IsTrue(resume.interactable);
            yield return Click(AtButton(resume));
            yield return AwaitScene("E0", 8);
            yield return null;
            _desk = UnityEngine.Object.FindAnyObjectByType<E0CouncilDesk>();
            Assert.AreEqual(TutorialStep.Replanning,Session.Step);
            Assert.AreEqual(MapLayer.Separated, Session.Layer);
            Assert.IsTrue(Session.Round.CouncilEscape && Session.Round.PipeLoaded && Session.Round.Assessment.WestDock);
            Assert.AreEqual(1, Session.Memories.Count);
            yield return Click(AtButton(_desk.Hud.SubmitPlan));
            Assert.AreEqual(RewindEnding.UndergroundEcho,Session.Submitted.Ending);
            yield return new WaitForSeconds(3.75f);
            Assert.NotNull(GameObject.Find("Flooded garage ramp"));
            Screenshot("notebook-underground-echo-film.png",2);
            yield return Await(() => Session.Step == TutorialStep.EndingReview,6,"Street memory opens.");
            Assert.IsTrue(_desk.Hud.NotebookOpen);
            Assert.That(SceneObject("Entry text").GetComponent<Text>().text,Does.Contain("studio"));
            yield return Click(AtButton(SceneObject("Next leaf").GetComponent<Button>()));
            Assert.That(SceneObject("Entry text").GetComponent<Text>().text,Does.Contain("bronze"));
            yield return Click(AtButton(SceneObject("Next leaf").GetComponent<Button>()));
            Assert.That(SceneObject("Entry text").GetComponent<Text>().text,Does.Contain("fortnight"));
            Screenshot("notebook-underground-street.png",2);
            yield return Click(AtButton(_desk.Hud.SubmitPlan));
            Assert.AreEqual(TutorialStep.Replanning,Session.Step);
            Assert.AreEqual(2,Session.Memories.Count);
            Assert.IsFalse(_desk.Hud.NotebookOpen);
        }

        [UnityTest]
        public IEnumerator NotebookContainsTenEstablishedPlacesTheirMemoriesAndOnlyAuthoredVoices()
        {
            yield return Click(AtButton(SceneObject("Open notebook").GetComponent<Button>()));
            var titles = new System.Collections.Generic.HashSet<string>();
            for (int i = 0; i < 10; i++)
            {
                var title = SceneObject("Entry title").GetComponent<Text>().text;
                Assert.IsTrue(titles.Add(title), title);
                var street = SceneObject("Entry text").GetComponent<Text>().text;
                Assert.IsNotEmpty(street);
                yield return Click(AtButton(SceneObject("Read the other side").GetComponent<Button>()));
                var memory = SceneObject("Entry text").GetComponent<Text>().text;
                Assert.IsNotEmpty(memory);
                Assert.AreNotEqual(street,memory);
                var voice = SceneObject("Pencilled note").GetComponent<Text>().text;
                if (title == "Clinic") Assert.IsEmpty(voice);
                if (title == "Market") Assert.That(voice,Does.Contain("Martha"));
                yield return Click(AtButton(SceneObject("Read the other side").GetComponent<Button>()));
                yield return Click(AtButton(SceneObject("Next leaf").GetComponent<Button>()));
            }
            Assert.Contains("Church and Cemetery",titles.ToList());
            Assert.IsFalse(SceneObject("Read street memories").GetComponent<Button>().interactable);
            Assert.AreEqual(TutorialStep.OpenCriteria,Session.Step);
        }

        [UnityTest]
        public IEnumerator CreditsShowsTheRequestedNamesAndBackReturnsToTheMenu()
        {
            yield return SceneManager.LoadSceneAsync("Menu");
            yield return null;
            var credits = GameObject.Find("CreditsButton")?.GetComponent<Button>();
            if (!credits)
                credits = UnityEngine.Object.FindObjectsByType<Button>(FindObjectsSortMode.None).Single(b =>
                    b.GetComponentInChildren<TMP_Text>()?.text == "Credits");
            yield return Click(AtButton(credits));
            var roster = GameObject.Find("Credits roster").GetComponent<TMP_Text>();
            roster.ForceMeshUpdate();
            var lines = System.Text.RegularExpressions.Regex.Replace(roster.text, "<[^>]+>", "")
                .Split(new[]{'\n'}, StringSplitOptions.RemoveEmptyEntries);
            CollectionAssert.AreEqual(new[]{ "Credits", "ThePiperofHamelin", "Blankie", "CamiloGLL", "dokighost", "Static_Vortex", "Marios",
                "Made using FMOD Studio by Firelight Technologies Pty Ltd." }, lines);
            Assert.IsFalse(roster.isTextOverflowing);
            yield return Click(AtButton(GameObject.Find("Back to main menu").GetComponent<Button>()));
            Assert.IsNull(GameObject.Find("Credits roster"));
            Assert.IsTrue(credits.gameObject.activeInHierarchy);
        }

        [UnityTest]
        public IEnumerator OverturnReturnsToTheRotationPromptAndKeepsACompletedExchange()
        {
            var map = Session.Board.Layout;
            var title = SceneObject("Instruction title").GetComponent<Text>();
            var instruction = SceneObject("Instruction").GetComponent<Text>();
            yield return ReadApprovalRules();
            yield return TurnWarehouse();
            yield return KeyPress(Key.E);
            Assert.AreEqual(TutorialStep.RotateWarehouse, Session.Step);
            Assert.That(title.text, Does.Contain("Rotate the warehouse"));
            Assert.That(instruction.text, Does.Contain("Tap Q").And.Contain("E to turn 90° clockwise"));
            Assert.That(SceneObject("Passing").GetComponent<Text>().text, Does.Contain("1/4"));
            var badge = _desk.transform.Find("Council desk/Operation hints").GetComponentsInChildren<Text>()
                .Single(t => t.name == "Name" && t.gameObject.activeInHierarchy);
            Assert.AreEqual("Warehouse", badge.text);
            Screenshot("over-rotation.png");
            yield return KeyPress(Key.Q);
            Assert.That(title.text, Does.Contain("Transport condition met"));
            yield return Click(AtPlot(map.market));
            yield return Click(AtPlot(map.exchangePlot));
            var destination = Session.Board.Find(map.market).Bounds;
            yield return Click(AtPlot(map.warehouse));
            yield return KeyPress(Key.Q);
            Assert.That(title.text, Does.Contain("Rotate the warehouse"));
            Assert.IsFalse(_desk.Hud.SubmitPlan.gameObject.activeInHierarchy);
            yield return KeyPress(Key.E);
            Assert.That(title.text, Does.Contain("Submit the plan"));
            Assert.IsTrue(_desk.Hud.SubmitPlan.isActiveAndEnabled && _desk.Hud.SubmitPlan.interactable);
            Assert.AreEqual(destination, Session.Board.Find(map.market).Bounds);
        }

        [UnityTest]
        public IEnumerator TrafficFramesTheMovingVehiclesWithIntroFilmThenReleasesTheCamera()
        {
            var map = Session.Board.Layout;
            var cinema = SceneObject("Traffic cinema");
            var heading = SceneObject("Map heading");
            Assert.IsFalse(cinema.activeInHierarchy);
            yield return ReadApprovalRules();
            yield return TurnWarehouse();
            yield return Click(AtPlot(map.market));
            yield return Click(AtPlot(map.exchangePlot));
            _desk.PlanCamera.transform.position += Vector3.right * 250;
            yield return Click(AtButton(_desk.Hud.SubmitPlan));
            Assert.AreEqual(TutorialStep.TrafficPreview, Session.Step);
            Assert.IsTrue(cinema.activeInHierarchy);
            Assert.IsFalse(heading.activeInHierarchy);
            var images = cinema.GetComponentsInChildren<RawImage>();
            CollectionAssert.AreEquivalent(new[] { "Left Film Strip", "Right Film Strip", "Dust and Scratches" }, images.Select(i => i.name));
            Assert.That(images.All(i => !i.raycastTarget));
            var strip = images.Single(i => i.name == "Left Film Strip");
            var firstUV = strip.uvRect.y;
            foreach (var route in new[] { map.throughRoute, map.turningRoute })
                foreach (var site in route)
                {
                    var pos = _desk.PlanCamera.WorldToViewportPoint(_desk.District.Center(site.Cell));
                    Assert.That(pos.x, Is.InRange(.05f, .95f));
                    Assert.That(pos.y, Is.InRange(.05f, .95f));
                }
            var through = _desk.transform.Find("Surface plan/Through traffic");
            var turning = _desk.transform.Find("Surface plan/Turning traffic");
            Vector3 begin = through.position, wait = turning.position, cameraStart = _desk.PlanCamera.transform.position;
            yield return KeyPress(Key.D);
            float shotSize = _desk.PlanCamera.orthographicSize;
            yield return KeyPress(Key.LeftCtrl, Key.Equals);
            Assert.AreEqual(shotSize, _desk.PlanCamera.orthographicSize);
            Assert.AreEqual(cameraStart, _desk.PlanCamera.transform.position);
            yield return Await(() => Vector3.Distance(begin, through.position) > 2f, 2, "The first vehicle crosses the junction.");
            Assert.AreNotEqual(firstUV, strip.uvRect.y);
            Screenshot("traffic-cinema.png");
            yield return Await(() => Vector3.Distance(wait, turning.position) > 2f, 5, "The turning vehicle follows the first.");
            Screenshot("traffic-turn.png");
            yield return Await(() => Session.Step == TutorialStep.Incident, 6, "The traffic film ends at the garage incident.");
            Assert.IsTrue(cinema.activeInHierarchy);
            yield return Await(() => Session.Elapsed>1.15f,3,"The road settles before the reveal.");
            var street = _desk.transform.Find("Surface plan/Streets/J7/Fractured carriageway");
            Assert.NotNull(street);
            Assert.Less(street.GetComponent<MeshFilter>().sharedMesh.bounds.min.y,-.65f);
            Screenshot("road-settlement.png",2);
            yield return Await(() => Session.Underground,4,"The camera crosses the road surface on its own.");
            yield return Await(() => Session.Elapsed>3.35f,3,"The broken coupling is visible.");
            var pipe = _desk.transform.Find("Underground survey/Old waterway/Failed water main");
            Assert.NotNull(pipe);
            Assert.That(Vector2.Distance(new Vector2(pipe.position.x,pipe.position.z),new Vector2(street.position.x,street.position.z)),Is.LessThan(.01f));
            Assert.Less(pipe.GetChild(0).localScale.x,.9f);
            Screenshot("failed-main.png",2);
            yield return Await(() => Session.Step == TutorialStep.Review,5,"The film releases camera control.");
            Assert.IsFalse(cinema.activeInHierarchy);
            Assert.IsTrue(heading.activeInHierarchy);
            Assert.AreEqual(E0DeskHud.MapViewport, _desk.PlanCamera.rect);
            var incidentView = _desk.PlanCamera.transform.position;
            yield return KeyPress(Key.D);
            Assert.AreNotEqual(incidentView, _desk.PlanCamera.transform.position);
        }

        [UnityTest]
        public IEnumerator TeamCameraControlsAndBothWarehouseTurnsWork()
        {
            yield return ReadApprovalRules();
            var camera = _desk.PlanCamera;
            Assert.NotNull(camera.GetComponent("CameraMain"));
            var before = camera.transform.position;
            yield return KeyPress(Key.D);
            Assert.Greater(camera.transform.position.x, before.x);
            yield return Click(AtPlot(Session.Board.Layout.warehouse));
            yield return KeyPress(Key.Q);
            Assert.AreEqual(TutorialStep.RotateWarehouse, Session.Step);
            Assert.AreEqual(3, Session.Board.Find(Session.Board.Layout.warehouse).Turns);
            yield return KeyPress(Key.R);
            Assert.AreEqual(3, Session.Board.Find(Session.Board.Layout.warehouse).Turns, "R leaves the building orientation unchanged.");
            yield return KeyPress(Key.E);
            Assert.AreEqual(0, Session.Board.Find(Session.Board.Layout.warehouse).Turns);
            yield return KeyPress(Key.E);
            Assert.AreEqual(TutorialStep.ExchangeMarket, Session.Step);
            yield return new WaitForSeconds(.7f);
            var warehouse = (Component)_desk.District.Building(Session.Board.Layout.warehouse);
            Assert.That(Quaternion.Angle(warehouse.transform.parent.rotation, Quaternion.Euler(0, 90, 0)), Is.LessThan(.5f));
            var cursor = UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Single(c => c.GetType().Name == "CellIndicator" && c.gameObject.activeInHierarchy);
            Assert.AreEqual(10f, cursor.transform.localScale.x);
        }

        private static Button ButtonCalling(string method, string objectName = null) => UnityEngine.Object.FindObjectsByType<Button>(FindObjectsSortMode.None)
            .Single(button => (objectName == null || button.name == objectName) &&
                Enumerable.Range(0, button.onClick.GetPersistentEventCount()).Any(i =>
                    button.onClick.GetPersistentTarget(i) && button.onClick.GetPersistentMethodName(i) == method));

        private static IEnumerator AwaitScene(string scene, float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (SceneManager.GetActiveScene().name != scene && Time.realtimeSinceStartup < end) yield return null;
            Assert.AreEqual(scene, SceneManager.GetActiveScene().name);
            yield return null;
        }

        private static IEnumerator Await(Func<bool> condition, float seconds, string message)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!condition() && Time.realtimeSinceStartup < end) yield return null;
            Assert.IsTrue(condition(), message);
        }

        private static GameObject SceneObject(string name) =>
            UnityEngine.Object.FindObjectsByType<RectTransform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Single(t => t.name == name && t.gameObject.scene == SceneManager.GetActiveScene()).gameObject;

        [UnityTest]
        public IEnumerator OperationHintsPulseInWhiteAndPassClicksThroughToTheBoard()
        {
            var hints = SceneObject("Operation hints");
            var group = hints.GetComponent<CanvasGroup>();
            Assert.IsFalse(group.interactable || group.blocksRaycasts);
            Assert.IsEmpty(hints.GetComponentsInChildren<Button>(true));
            Assert.IsEmpty(hints.GetComponentsInChildren<Image>(true));
            foreach (var text in hints.GetComponentsInChildren<Text>(true))
            {
                Assert.AreEqual(Color.white, text.color);
                Assert.IsFalse(text.raycastTarget);
            }
            float start = group.alpha;
            yield return Await(() => Mathf.Abs(group.alpha - start) > .08f, 2, "Guidance text visibly pulses.");
            var prompt = (RectTransform)SceneObject("Instruction").transform;
            var point = RectTransformUtility.WorldToScreenPoint(null, prompt.TransformPoint(prompt.rect.center));
            yield return Click(point);
            yield return KeyPress(Key.E);
            Assert.AreEqual(TutorialStep.OpenCriteria, Session.Step);
            Assert.IsFalse(_desk.Hud.SubmitPlan.gameObject.activeSelf);
            yield return ReadApprovalRules();
            var camera = _desk.PlanCamera;
            string id = Session.Board.Layout.warehouse;
            var warehouse = camera.WorldToScreenPoint(_desk.District.Center(Session.Board.Find(id).Bounds) + Vector3.up * 1.5f);
            camera.transform.position += camera.ScreenToWorldPoint(warehouse) - camera.ScreenToWorldPoint(new Vector3(point.x, point.y, warehouse.z));
            yield return Click(point);
            Assert.AreEqual(id, _desk.Selected, "The real building under the guidance receives the click.");
        }

        [UnityTest]
        public IEnumerator ControlPlusAndMinusZoomAtThePannedPositionAndRespectBounds()
        {
            var cam = _desk.PlanCamera;
            float normal = cam.orthographicSize;
            yield return KeyPress(Key.D);
            Vector3 panned = cam.transform.position;
            yield return KeyPress(Key.Equals);
            yield return KeyPress(Key.Minus);
            yield return KeyPress(Key.O);
            Assert.AreEqual(normal, cam.orthographicSize);
            Assert.IsNull(_desk.Hud.transform.Find("Council desk/Map heading/Overview"));
            yield return KeyPress(Key.LeftCtrl, Key.LeftShift, Key.Equals);
            float closer = cam.orthographicSize;
            Assert.Less(closer, normal);
            Assert.AreEqual(panned, cam.transform.position);
            yield return KeyPress(Key.RightCtrl, Key.NumpadMinus);
            Assert.That(cam.orthographicSize, Is.EqualTo(normal).Within(.001f));
            yield return KeyPress(Key.RightCtrl, Key.NumpadPlus);
            Assert.That(cam.orthographicSize, Is.EqualTo(closer).Within(.001f));
            yield return KeyPress(Key.LeftCtrl, Key.Minus);
            Assert.That(cam.orthographicSize, Is.EqualTo(normal).Within(.001f));
            for (int i = 0; i < 7; i++) yield return KeyPress(Key.LeftCtrl, Key.Equals);
            var nearest = cam.orthographicSize;
            yield return KeyPress(Key.LeftCtrl, Key.NumpadPlus);
            Assert.AreEqual(nearest, cam.orthographicSize);
            Assert.Greater(nearest, 0);
            for (int i = 0; i < 11; i++) yield return KeyPress(Key.RightCtrl, Key.Minus);
            float farthest = cam.orthographicSize;
            yield return KeyPress(Key.LeftCtrl, Key.NumpadMinus);
            Assert.AreEqual(farthest, cam.orthographicSize);
            Assert.Greater(farthest, normal);
            Assert.AreEqual(panned, cam.transform.position);
        }

        [UnityTest]
        public IEnumerator AllDistrictLabelsUseTheRegularOpeningFont()
        {
            var labels = _desk.Hud.GetComponentsInChildren<Text>(true);
            Assert.IsNotEmpty(labels);
            foreach (var label in labels)
            {
                Assert.AreEqual("Baskervville-Regular", label.font.name, label.name);
                Assert.AreEqual(FontStyle.Normal, label.fontStyle, label.name);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator EachPressTurnsAnEligiblePlotOnceInEitherDirection()
        {
            yield return ReadApprovalRules();
            string id = Session.Board.Layout.market;
            yield return Click(AtPlot(id));
            Plot market = Session.Board.Find(id);
            for (int i = 1; i <= 4; i++)
            {
                yield return KeyPress(Key.Q);
                Assert.AreEqual((4 - i) % 4, market.Turns);
            }
            for (int i = 1; i <= 4; i++)
            {
                yield return KeyPress(Key.E);
                Assert.AreEqual(i % 4, market.Turns);
            }
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.Q));
            yield return new WaitForSecondsRealtime(.4f);
            Assert.AreEqual(3, market.Turns, "Holding Q cannot repeat.");
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.Q, Key.E));
            yield return null;
            yield return null;
            Assert.AreEqual(0, market.Turns, "A new E press counts while Q is held.");
            yield return new WaitForSecondsRealtime(.4f);
            Assert.AreEqual(0, market.Turns, "Holding E counts as a single press.");
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.Q));
            yield return null;
            yield return null;
            Assert.AreEqual(0, market.Turns, "Releasing E cannot create another Q turn.");
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            yield return null;
            Assert.AreEqual(TutorialStep.RotateWarehouse, Session.Step);
            yield return TurnWarehouse();
            Assert.That(SceneObject("Instruction title").GetComponent<Text>().text, Does.Contain("Transport condition met"));
            yield return Click(AtPlot(Session.Board.Layout.garage));
            yield return KeyPress(Key.E);
            Assert.AreEqual(1, Session.Board.Find(Session.Board.Layout.garage).Turns);
            Assert.AreEqual(Vector2Int.right, Session.Board.Find(Session.Board.Layout.garage).EntranceNormal);
        }

        [UnityTest]
        public IEnumerator PlanningPrefabsWorkWithoutAnE0Desk()
        {
            var previous = SceneManager.GetActiveScene();
            var other = SceneManager.CreateScene("Independent planning map");
            SceneManager.SetActiveScene(other);
            yield return SceneManager.UnloadSceneAsync(previous);
            var canvas = new GameObject("Map UI", typeof(RectTransform), typeof(Canvas)).GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Planning/ApprovalSidebar.prefab").GetComponent<ApprovalSidebar>();
            var sidebar = UnityEngine.Object.Instantiate(prefab, canvas.transform, false);
            var profile = ScriptableObject.CreateInstance<ApprovalProfile>();
            JsonUtility.FromJsonOverwrite("{\"rules\":[{\"Criterion\":4,\"Title\":\"Drain\",\"Explanation\":\"Leave the drain clear.\"}],\"requiredCount\":1}", profile);
            sidebar.Bind(profile);
            var drawer = sidebar.transform.Find("Approval drawer");
            sidebar.transform.Find("Approval criteria").GetComponent<Button>().onClick.Invoke();
            yield return Await(() => ((RectTransform)drawer).anchoredPosition.x <= -365f, 2, "Sidebar opens on an independent map.");
            sidebar.Show(profile.Evaluate(ApprovalCriterion.Housing, true));
            var row = drawer.Find("Review/Criterion 1");
            Assert.AreEqual("Drain", row.Find("Criterion").GetComponent<Text>().text);
            Assert.AreEqual("OPEN", row.Find("Result").GetComponent<Text>().text);
            var verdict = profile.Evaluate(ApprovalCriterion.Drainage, false);
            sidebar.Show(verdict);
            Assert.IsTrue(verdict.Approved);
            Assert.AreEqual("PASS", row.Find("Result").GetComponent<Text>().text);
            Assert.IsNull(drawer.Find("Review/Criterion 2"));
            Assert.IsFalse(drawer.Find("Review/Vehicle access").gameObject.activeSelf);
            UnityEngine.Object.Destroy(profile);

            var building = new GameObject("Rectangular building").AddComponent<RotatableBuilding>();
            building.Configure(new Vector2Int(2, 3), 0);
            var origin = new Vector2Int(4, 2);
            for (int i = 0; i < 4; i++)
            {
                int next = (i + 1) % 4;
                Assert.IsTrue(building.TryRotate(origin, 1, (bounds, turns) =>
                    turns == next && bounds.Equals(new RectInt(origin, next % 2 == 1 ? new Vector2Int(3, 2) : new Vector2Int(2, 3)))));
            }
            Assert.AreEqual(0, building.Turns);
            Assert.IsFalse(building.TryRotate(origin, -1, (bounds, turns) => false));
            Assert.AreEqual(0, building.Turns);
            Assert.IsTrue(building.TryRotate(origin, -1, (bounds, turns) => true));
            Assert.AreEqual(3, building.Turns);
            Assert.Less(Quaternion.Angle(building.transform.localRotation, Quaternion.Euler(0, 270, 0)), .01f);
        }

        [UnityTest]
        public IEnumerator ApprovalTabSlidesBothWaysAndTracksLiveApproval()
        {
            var tab = SceneObject("Approval criteria").GetComponent<Button>();
            var label = tab.transform.Find("Passing").GetComponent<Text>();
            var drawer = (RectTransform)SceneObject("Approval drawer").transform;
            var count = drawer.Find("Review/Count").GetComponent<Text>();
            Vector2 handle = AtButton(tab);
            Assert.IsFalse(drawer.gameObject.activeSelf);
            Assert.That(label.text, Does.Contain("1/4"));
            Screenshot("approval-closed.png");

            yield return Click(handle);
            yield return Await(() => drawer.anchoredPosition.x < 0 && drawer.anchoredPosition.x > -drawer.rect.width, 2, "The panel slides in from the right.");
            yield return Await(() => Mathf.Approximately(drawer.anchoredPosition.x, -drawer.rect.width) && Session.Step == TutorialStep.ReadCriteria, 2, "The panel opens and the tutorial receives the completed slide event.");
            Assert.That(Vector2.Distance(handle, AtButton(tab)), Is.LessThan(1));
            Assert.That(count.text, Does.Contain("1 / 4"));
            for (int i = 0; i < PlanReview.Rules.Count; i++)
            {
                var row = drawer.Find("Review/Criterion " + (i + 1));
                Assert.AreEqual(PlanReview.Rules[i].Explanation, row.Find("Detail").GetComponent<Text>().text);
                Assert.AreEqual(Session.Approval.Meets(PlanReview.Rules[i].Criterion) ? "PASS" : "OPEN", row.Find("Result").GetComponent<Text>().text);
            }
            Assert.AreEqual(TutorialStep.ReadCriteria, Session.Step);
            Assert.That(SceneObject("Instruction title").GetComponent<Text>().text, Does.Contain("four approval checks"));
            Screenshot("rule-guide.png");
            yield return Click(AtPlot(Session.Board.Layout.warehouse));
            Assert.AreEqual(TutorialStep.VehicleEntrances, Session.Step);
            var gates = _desk.District.GetComponentsInChildren<Transform>().Where(t => t.name=="Vehicle entrance").ToArray();
            Assert.AreEqual(3,gates.Length);
            float scale = gates[0].localScale.x;
            yield return Await(() => Mathf.Abs(gates[0].localScale.x-scale)>.14f,2,"Vehicle entrance markers pulse.");
            Assert.IsTrue(gates.All(t => Mathf.Approximately(t.localScale.x,gates[0].localScale.x)));
            Screenshot("entrance-guide.png",2);
            yield return TurnWarehouse();
            Assert.That(SceneObject("Instruction title").GetComponent<Text>().text, Does.Contain("Transport condition met"));
            Assert.AreEqual(TutorialStep.ExchangeMarket, Session.Step);
            Assert.That(count.text, Does.Contain("2 / 4"));
            Assert.AreEqual("PASS", drawer.Find("Review/Criterion 1/Result").GetComponent<Text>().text);
            Screenshot("approval-open.png");

            yield return Click(handle);
            yield return Await(() => drawer.anchoredPosition.x > -drawer.rect.width && drawer.anchoredPosition.x < 0, 2, "The panel slides back out.");
            yield return Await(() => !drawer.gameObject.activeSelf, 2, "The closed drawer releases its area.");
            yield return ExchangeAndSubmit();
            Assert.AreEqual(TutorialStep.TrafficPreview, Session.Step);
            Assert.That(label.text, Does.Contain("3/4"));
            Assert.IsTrue(tab.isActiveAndEnabled);
            yield return Await(() => Session.Step == TutorialStep.Review, 14, "The film opens the underground survey.");
            yield return Click(handle);
            yield return Await(() => Mathf.Approximately(drawer.anchoredPosition.x, -drawer.rect.width), 2, "The same tab opens underground.");
            Assert.That(count.text, Does.Contain("3 / 4"));
            yield return KeyPress(Key.LeftShift);
            yield return KeyPress(Key.LeftShift);
            yield return Click(AtButton(_desk.Hud.Secondary));
            Assert.That(count.text, Does.Contain("1 / 4"));
            Assert.IsTrue(tab.isActiveAndEnabled);
        }

        [UnityTest]
        public IEnumerator ApprovalDrawerReversesInFlightAndPreventsClickThrough()
        {
            var tab = SceneObject("Approval criteria").GetComponent<Button>();
            var drawer = (RectTransform)SceneObject("Approval drawer").transform;
            tab.onClick.Invoke();
            yield return Await(() => drawer.anchoredPosition.x < -drawer.rect.width * .25f, 2, "The drawer begins moving.");
            float previous = drawer.anchoredPosition.x;
            Assert.Greater(previous, -drawer.rect.width);
            tab.onClick.Invoke();
            Assert.AreEqual(previous, drawer.anchoredPosition.x, "Reversing the slide preserves its current position.");
            yield return Await(() => drawer.anchoredPosition.x > previous, 2, "The drawer reverses direction.");
            yield return Await(() => !drawer.gameObject.activeSelf, 2, "The reversed slide closes cleanly.");

            yield return Click(AtButton(tab));
            yield return Await(() => Mathf.Approximately(drawer.anchoredPosition.x, -drawer.rect.width), 2, "The drawer reopens.");
            yield return KeyPress(Key.Escape);
            Assert.AreEqual(0f, Time.timeScale);
            yield return Click(AtButton(ButtonCalling("ResumeGame")));
            Assert.IsTrue(drawer.gameObject.activeInHierarchy);

            // Pan a real selectable warehouse under the drawer, then use the same pointer position twice.
            var camera = _desk.PlanCamera;
            string warehouse = Session.Board.Layout.warehouse;
            var at = camera.WorldToScreenPoint(_desk.District.Center(Session.Board.Find(warehouse).Bounds) + Vector3.up * 1.5f);
            var covered = at;
            covered.x = RectTransformUtility.WorldToScreenPoint(null, drawer.TransformPoint(drawer.rect.center)).x;
            camera.transform.position += camera.ScreenToWorldPoint(at) - camera.ScreenToWorldPoint(covered);
            Assert.IsTrue(RectTransformUtility.RectangleContainsScreenPoint(drawer, covered));
            Assert.AreEqual(warehouse, _desk.District.Pick(camera, covered).Id);
            yield return Click(covered);
            Assert.IsNull(_desk.Selected, "The drawer consumes the click above the warehouse.");
            yield return Click(AtButton(tab));
            yield return Await(() => !drawer.gameObject.activeSelf, 2, "Map interaction returns after closing.");
            yield return Click(covered);
            Assert.AreEqual(warehouse, _desk.Selected);
        }

        private static IEnumerator CheckScreenFade(GameObject oldView, GameObject newView, Button button, Button competing = null)
        {
            Assert.IsTrue(oldView.activeInHierarchy);
            Assert.IsFalse(newView.activeInHierarchy);
            button.onClick.Invoke();
            var curtain = UnityEngine.Object.FindObjectsByType<CanvasGroup>(FindObjectsSortMode.None)
                .Single(c => c.transform.root.GetComponent("SettingsFade"));
            Assert.AreEqual(0f, curtain.alpha, .001f);
            if (competing) competing.onClick.Invoke();
            yield return Await(() => curtain.alpha > .01f && curtain.alpha < .99f, 3, "The old view fades to black.");
            Assert.IsTrue(oldView.activeInHierarchy);
            Assert.IsFalse(newView.activeInHierarchy);
            foreach (Vector2 pos in new[] { new Vector2(2, 2), new Vector2(Screen.width - 2, Screen.height - 2) })
            {
                var hits = new System.Collections.Generic.List<RaycastResult>();
                EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = pos }, hits);
                Assert.AreEqual(curtain.gameObject, hits.First().gameObject, "The fade covers the whole screen and blocks input.");
            }
            yield return Await(() => newView.activeInHierarchy, 3, "Destination is shown.");
            Assert.IsFalse(oldView.activeInHierarchy);
            Assert.AreEqual(1f, curtain.alpha, .001f, "Navigation changes at full black.");
            yield return Await(() => curtain.alpha < .99f && curtain.alpha > .01f, 3, "The destination fades into view.");
            yield return Await(() => !curtain.gameObject.activeInHierarchy, 3, "The fade releases input.");
            Assert.AreEqual(0f, curtain.alpha, .001f);
            var focus = EventSystem.current.currentSelectedGameObject;
            Assert.IsTrue(focus && focus.activeInHierarchy && focus.GetComponent<Selectable>().IsInteractable());
        }

        [UnityTest]
        public IEnumerator SettingsMenuAndAllTabsSwitchOnlyAtFullBlack()
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/E0/Scenes/Menu.unity", new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            var home = SceneObject("MainScreen");
            var settings = SceneObject("Settings Menu");
            yield return CheckScreenFade(home, settings, ButtonCalling("OpenSettings"));
            var display = SceneObject("DisplayPage");
            var sound = SceneObject("SoundPage");
            var controls = SceneObject("ControlsPage");
            Assert.IsTrue(sound.activeInHierarchy, "The team's Settings prefab opens on Sound.");
            var displays = ButtonCalling("ShowTab", "DisplayTab");
            var sounds = ButtonCalling("ShowTab", "SoundTab");
            var bindings = ButtonCalling("ShowTab", "ControlsTab");
            yield return CheckScreenFade(sound, display, displays, bindings);
            yield return CheckScreenFade(display, controls, bindings);
            Assert.That(controls.GetComponentsInChildren<TMP_Text>().Any(text => text.text.Contains("E clockwise")));
            yield return CheckScreenFade(controls, sound, sounds);
            sounds.onClick.Invoke();
            Assert.IsFalse(UnityEngine.Object.FindObjectsByType<CanvasGroup>(FindObjectsSortMode.None).Any(c => c.transform.root.GetComponent("SettingsFade")));
            yield return CheckScreenFade(settings, home, ButtonCalling("Back"));
        }

        private static Vector2 SettingsPoint(RectTransform rect, float x, float y)
        {
            Vector3 point = rect.TransformPoint(Rect.NormalizedToPoint(rect.rect, new Vector2(x, y)));
            return RectTransformUtility.WorldToScreenPoint(null, point);
        }

        private static void AssertFullScreenSettings(GameObject settings)
        {
            var paper = settings.GetComponentsInChildren<Image>().Single(image => image.name.Trim() == "Settings Panel");
            Canvas.ForceUpdateCanvases();
            Assert.That(Vector2.Distance(SettingsPoint(paper.rectTransform, 0, 0), Vector2.zero), Is.LessThan(1f));
            Assert.That(Vector2.Distance(SettingsPoint(paper.rectTransform, 1, 1),
                new Vector2(Screen.width, Screen.height)), Is.LessThan(1f));
            Assert.That(paper.color.a, Is.InRange(.65f, .85f));
            Assert.That(Mathf.Min(paper.color.r, paper.color.g, paper.color.b), Is.GreaterThan(.78f));
            Assert.That(Mathf.Abs(paper.color.r - paper.color.b), Is.LessThan(.04f));
            foreach (var point in new[] { new Vector2(2, 2), new Vector2(Screen.width - 2, Screen.height - 2) })
            {
                var hits = new System.Collections.Generic.List<RaycastResult>();
                EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = point }, hits);
                Assert.IsTrue(hits.Count > 0 && hits[0].gameObject.transform.IsChildOf(settings.transform),
                    "The settings screen must catch clicks all the way to the edges.");
            }
        }

        private IEnumerator CheckPausedVolume()
        {
            string[] rows = { "MasterVolume", "MusicVolume", "SFXVolume" };
            string[] buses = { "bus:/", "bus:/Music", "bus:/Sound Effects" };
            string[] preferences = { "Cardo.Audio.Master", "Cardo.Audio.Music", "Cardo.Audio.Effects" };
            for (int i = 0; i < rows.Length; i++)
            {
                var row = SceneObject(rows[i]);
                var slider = row.GetComponentInChildren<Slider>();
                float original = slider.value;
                bool wasSaved = PlayerPrefs.HasKey(preferences[i]);
                try
                {
                    float target = original > .5f ? .25f : .75f;
                    yield return Click(SettingsPoint((RectTransform)slider.transform, target, .5f));
                    Assert.That(slider.value, Is.EqualTo(target).Within(.06f));
                    Assert.AreEqual((slider.value * 100f).ToString("0"), row.transform.Find("Value").GetComponent<TMP_Text>().text);
                    Assert.AreEqual(FMOD.RESULT.OK, FMODUnity.RuntimeManager.StudioSystem.getBus(buses[i], out var bus));
                    Assert.AreEqual(FMOD.RESULT.OK, bus.getVolume(out float gain));
                    Assert.That(gain, Is.EqualTo(slider.value).Within(.001f), buses[i]);
                    Assert.That(PlayerPrefs.GetFloat(preferences[i], -1), Is.EqualTo(gain).Within(.001f));
                    if (i == 0) Assert.That(AudioListener.volume, Is.EqualTo(gain).Within(.001f));
                    if (i == 2)
                    {
                        var audio = GameObject.FindWithTag("MusicManager").GetComponent<AudioSource>();
                        Assert.That(audio.volume, Is.EqualTo(gain).Within(.001f));
                    }
                }
                finally
                {
                    slider.value = original;
                    if (!wasSaved) PlayerPrefs.DeleteKey(preferences[i]);
                }
            }
        }

        [UnityTest]
        public IEnumerator SettingsButtonsAndEscapeWorkOnThePausedClock()
        {
            yield return KeyPress(Key.Escape);
            Assert.AreEqual(0f, Time.timeScale);
            var settings = SceneObject("Settings Menu");
            yield return Click(AtButton(ButtonCalling("OpenSettings")));
            yield return Await(() => settings.activeInHierarchy, 3, "Clicking Settings from pause opens it.");
            var curtain = UnityEngine.Object.FindObjectsByType<CanvasGroup>(FindObjectsSortMode.None)
                .Single(c => c.transform.root.GetComponent("SettingsFade"));
            yield return Await(() => !curtain.gameObject.activeInHierarchy, 3, "Settings fades in on the paused clock.");
            AssertFullScreenSettings(settings);
            yield return CheckPausedVolume();
            var display = SceneObject("DisplayPage");
            Assert.IsFalse(display.activeInHierarchy);
            yield return Click(AtButton(ButtonCalling("ShowTab", "DisplayTab")));
            yield return Await(() => display.activeInHierarchy && !curtain.gameObject.activeInHierarchy, 3, "A real pointer click opens Display from pause.");
            var mode = display.transform.Find("DisplayMode").GetComponentInChildren<TMP_Dropdown>();
            yield return Click(SettingsPoint((RectTransform)mode.transform, .5f, .5f));
            Assert.IsTrue(mode.IsExpanded, "Display mode options open on the paused clock.");
            yield return Click(new Vector2(Screen.width * .84f, Screen.height * .90f));
            yield return Await(() => !mode.IsExpanded, 3, "An outside click closes the options.");

            var controls = SceneObject("ControlsPage");
            yield return Click(AtButton(ButtonCalling("ShowTab", "ControlsTab")));
            yield return Await(() => controls.activeInHierarchy && !curtain.gameObject.activeInHierarchy, 3, "The keyboard reference is visible.");
            var labels = controls.GetComponentsInChildren<TMP_Text>();
            CollectionAssert.IsSubsetOf(new[] { "Q", "E", "Ctrl + Plus", "Ctrl + Minus", "W", "A", "S", "D", "Esc" },
                labels.Select(label => label.text).ToArray());
            foreach (var label in labels)
            {
                label.ForceMeshUpdate();
                Assert.IsFalse(label.isTextTruncated, label.text);
            }
            Assert.AreEqual(0f, Time.timeScale);
            yield return Click(AtButton(ButtonCalling("Back", "BackButton")));
            yield return Await(() => !settings.activeInHierarchy && !curtain.gameObject.activeInHierarchy, 3, "Back returns to the pause menu.");
            Assert.AreEqual(0f, Time.timeScale);
            yield return Click(AtButton(ButtonCalling("OpenSettings")));
            yield return Await(() => settings.activeInHierarchy && !curtain.gameObject.activeInHierarchy, 3, "Settings can reopen from pause.");
            yield return KeyPress(Key.Escape);
            yield return Await(() => !settings.activeInHierarchy && !curtain.gameObject.activeInHierarchy, 3, "Escape fades back to pause.");
            Assert.AreEqual(0f, Time.timeScale);
            yield return Click(AtButton(ButtonCalling("ResumeGame")));
            Assert.AreEqual(1f, Time.timeScale);
        }

        private IEnumerator OpenControls(Key pauseKey)
        {
            yield return KeyPress(pauseKey);
            yield return Click(AtButton(ButtonCalling("OpenSettings")));
            var settings = SceneObject("Settings Menu");
            yield return Await(() => settings.activeInHierarchy && !Fading(), 4, "Pause settings opened.");
            yield return Click(AtButton(ButtonCalling("ShowTab", "ControlsTab")));
            yield return Await(() => SceneObject("ControlsPage").activeInHierarchy && !Fading(), 4, "Controls opened.");
        }

        private static bool Fading() => UnityEngine.Object.FindObjectsByType<CanvasGroup>(FindObjectsSortMode.None)
            .Any(group => group.transform.root.GetComponent("SettingsFade"));

        private IEnumerator ResumeFromSettings()
        {
            yield return Click(AtButton(ButtonCalling("Back", "BackButton")));
            yield return Await(() => !SceneObject("Settings Menu").activeInHierarchy && !Fading(), 4, "Returned to pause.");
            yield return Click(AtButton(ButtonCalling("ResumeGame")));
            Assert.AreEqual(1f, Time.timeScale);
        }

        [UnityTest]
        public IEnumerator RemappedButtonsDriveTheBoardAndRestoreDefaults()
        {
            yield return ReadApprovalRules();
            yield return OpenControls(Key.Escape);
            var commands = (E0Command[])Enum.GetValues(typeof(E0Command));
            var newKeys = new[] { Key.T, Key.F, Key.G, Key.H, Key.Y, Key.U, Key.I, Key.O, Key.P };
            for (int i = 0; i < commands.Length; i++)
            {
                var button = SceneObject("Bind " + commands[i]).GetComponent<Button>();
                yield return Click(AtButton(button));
                if (i == 0)
                {
                    yield return KeyPress(Key.A);
                    Assert.That(SceneObject("Binding status").GetComponent<TMP_Text>().text, Does.Contain("in use"));
                    yield return KeyPress(Key.Escape);
                    Assert.That(SceneObject("Binding status").GetComponent<TMP_Text>().text, Does.Contain("cancelled"));
                    Assert.IsTrue(SceneObject("ControlsPage").activeInHierarchy);
                    yield return Click(AtButton(button));
                }
                yield return KeyPress(newKeys[i]);
                Assert.AreEqual(newKeys[i].ToString(), _desk.KeyBindings.Label(commands[i]));
                Assert.That(button.GetComponentInChildren<TMP_Text>().text, Does.EndWith(newKeys[i].ToString()));
            }
            yield return ResumeFromSettings();
            var cam = _desk.PlanCamera;
            Vector3 start = cam.transform.position;
            yield return KeyPress(Key.D);
            Assert.AreEqual(start, cam.transform.position);
            foreach (Key key in new[] { Key.T, Key.F, Key.G, Key.H })
            {
                var before = cam.transform.position;
                yield return KeyPress(key);
                Assert.That(Vector3.Distance(before, cam.transform.position), Is.GreaterThan(.001f), key.ToString());
            }
            yield return Click(AtPlot(Session.Board.Layout.warehouse));
            var plot = Session.Board.Find(Session.Board.Layout.warehouse);
            yield return KeyPress(Key.E);
            Assert.AreEqual(0, plot.Turns);
            Assert.That(SceneObject("Instruction").GetComponent<Text>().text, Does.Contain("or U"));
            yield return KeyPress(Key.Y);
            Assert.AreEqual(3, plot.Turns);
            yield return KeyPress(Key.U);
            Assert.AreEqual(0, plot.Turns);
            yield return KeyPress(Key.U);
            Assert.AreEqual(TutorialStep.ExchangeMarket, Session.Step);
            float size = cam.orthographicSize;
            yield return KeyPress(Key.I);
            Assert.AreEqual(size, cam.orthographicSize);
            yield return KeyPress(Key.LeftCtrl, Key.I);
            Assert.Less(cam.orthographicSize, size);
            yield return KeyPress(Key.LeftCtrl, Key.O);
            Assert.AreEqual(size, cam.orthographicSize);
            yield return KeyPress(Key.Escape);
            Assert.AreEqual(1f, Time.timeScale);
            yield return OpenControls(Key.P);
            yield return Click(AtButton(SceneObject("Restore defaults").GetComponent<Button>()));
            CollectionAssert.AreEqual(new[] { "W", "A", "S", "D", "Q", "E", "Plus", "Minus", "Esc" },
                commands.Select(_desk.KeyBindings.Label).ToArray());
            foreach (var command in commands) Assert.IsFalse(PlayerPrefs.HasKey(KeyPreference(command)));
            yield return ResumeFromSettings();
            yield return KeyPress(Key.P);
            Assert.AreEqual(1f, Time.timeScale);
            yield return KeyPress(Key.Escape);
            Assert.AreEqual(0f, Time.timeScale);
        }

        private const string DescriptionFolder = "Assets/BuildingDescriptions/";

        [UnityTest]
        public IEnumerator SurfaceHoverMatchesTheDocumentedPlotsAndClearsBlankPlots()
        {
            var catalog = UnityEditor.AssetDatabase.LoadAssetAtPath<BuildingDescriptionCatalog>(DescriptionFolder + "MirrorholdBuildingDescriptions.asset");
            var panel = SceneObject("Building description");
            var title = SceneObject("Building title").GetComponent<Text>();
            var body = SceneObject("Building text").GetComponent<Text>();
            var cam = _desk.PlanCamera;
            var original = cam.transform.position;
            Vector2 point = cam.pixelRect.center;
            int withText = 0;
            foreach (var plot in Session.Board.Plots)
            {
                Vector3 screen = cam.WorldToScreenPoint(_desk.District.Center(plot.Bounds) + Vector3.up * 1.5f);
                cam.transform.position += cam.ScreenToWorldPoint(screen) - cam.ScreenToWorldPoint(new Vector3(point.x, point.y, screen.z));
                yield return Pointer(point, false);
                // The setting document describes the school and its playground together.
                var entry = catalog.Find(plot.Definition.use == "Playground" ? "School" : plot.Definition.use);
                bool described = entry != null;
                Assert.AreEqual(described, panel.activeInHierarchy, plot.Id);
                Assert.AreEqual(described ? entry.Title : "", title.text, plot.Id);
                Assert.AreEqual(described ? entry.Description : "", body.text, plot.Id);
                if (described) withText++;
            }
            Assert.AreEqual(15, withText);
            Assert.IsNull(_desk.Selected);
            Assert.AreEqual(TutorialStep.OpenCriteria, Session.Step);
            Assert.IsFalse(panel.GetComponentInParent<CanvasGroup>(true).blocksRaycasts);
            Assert.IsTrue(panel.GetComponentsInChildren<Graphic>(true).All(g => !g.raycastTarget));
            cam.transform.position = original;
            yield return Pointer(AtPlot("warehouse"), false);
            Assert.That(body.text, Does.StartWith("A low, long building of grey-white and rust."));
            Screenshot("building-hover.png");
            var road = _desk.District.Center(new Vector2Int(5, 8));
            yield return Pointer(cam.WorldToScreenPoint(road), false);
            Assert.IsFalse(panel.activeInHierarchy);
            Assert.IsEmpty(body.text);
        }

        [UnityTest]
        public IEnumerator BuildingDescriptionsFollowExchangeAndRespectTheDeskOverlays()
        {
            var map = Session.Board.Layout;
            var panel = SceneObject("Building description");
            var title = SceneObject("Building title").GetComponent<Text>();
            yield return Pointer(AtPlot(map.warehouse), false);
            Assert.IsTrue(panel.activeInHierarchy);
            yield return KeyPress(Key.Escape);
            Assert.IsFalse(panel.activeInHierarchy);
            yield return Click(AtButton(ButtonCalling("ResumeGame")));
            yield return Pointer(AtButton(SceneObject("Approval criteria").GetComponent<Button>()), false);
            Assert.IsFalse(panel.activeInHierarchy);
            yield return ReadApprovalRules();
            yield return TurnWarehouse();

            Vector2 oldMarket = AtPlot(map.market), oldHomes = AtPlot(map.exchangePlot);
            yield return Pointer(oldMarket, true);
            yield return Pointer(oldHomes, true);
            Assert.IsFalse(panel.activeInHierarchy, "The building being dragged and the exchange preview do not show lore.");
            yield return Pointer(oldHomes, false);
            Assert.AreEqual(TutorialStep.Submit, Session.Step);
            Assert.AreEqual("Market", title.text);
            yield return Pointer(oldMarket, false);
            Assert.AreEqual("Resident House / Housing Block", title.text);

            yield return Click(AtButton(_desk.Hud.SubmitPlan));
            yield return Pointer(AtPlot(map.garage), false);
            Assert.AreEqual(TutorialStep.TrafficPreview, Session.Step);
            Assert.IsFalse(panel.activeInHierarchy);
            yield return Await(() => Session.Step == TutorialStep.Review, 16f, "The film finishes underground.");
            yield return Pointer(AtPlot(map.garage), false);
            Assert.IsTrue(Session.Underground);
            Assert.IsFalse(panel.activeInHierarchy);
            Assert.IsEmpty(title.text);
        }

        [UnityTest]
        public IEnumerator HoverPrefabWorksOnAnotherMapWithOnlyAColliderAndCatalogKey()
        {
            var previous = SceneManager.GetActiveScene();
            var other = SceneManager.CreateScene("Hover component verification");
            SceneManager.SetActiveScene(other);
            yield return SceneManager.UnloadSceneAsync(previous);
            Assert.IsFalse(UnityEngine.Object.FindAnyObjectByType<E0CouncilDesk>());

            var camera = new GameObject("Map camera").AddComponent<Camera>();
            camera.tag = "MainCamera";
            camera.transform.position = Vector3.back * 10;
            camera.orthographic = true;
            var canvas = new GameObject("Map UI", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster)).GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            if (!EventSystem.current) new GameObject("Map event system", typeof(EventSystem), typeof(InputSystemUIInputModule));
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(DescriptionFolder + "BuildingHoverTooltip.prefab");
            var tooltip = UnityEngine.Object.Instantiate(prefab, canvas.transform, false);
            var panel = tooltip.transform.Find("Building description") as RectTransform;
            var body = panel.Find("Building text").GetComponent<Text>();
            var target = new GameObject("Map building").AddComponent<BuildingDescriptionTarget>();
            target.DescriptionKey = "Church";
            var roof = GameObject.CreatePrimitive(PrimitiveType.Cube);
            roof.transform.SetParent(target.transform, false);

            foreach (var fraction in new[] { new Vector2(.02f, .03f), new Vector2(.98f, .03f), new Vector2(.98f, .97f), new Vector2(.02f, .97f) })
            {
                Vector2 point = new Vector2(Screen.width * fraction.x, Screen.height * fraction.y);
                target.transform.position = camera.ScreenToWorldPoint(new Vector3(point.x, point.y, 10));
                Physics.SyncTransforms();
                yield return Pointer(point, false);
                Assert.IsTrue(panel.gameObject.activeInHierarchy);
                Assert.That(body.text, Does.StartWith("A Gothic spire"));
                var corners = new Vector3[4];
                panel.GetWorldCorners(corners);
                Assert.That(corners[0].x, Is.GreaterThanOrEqualTo(0));
                Assert.That(corners[0].y, Is.GreaterThanOrEqualTo(0));
                Assert.That(corners[2].x, Is.LessThanOrEqualTo(Screen.width));
                Assert.That(corners[2].y, Is.LessThanOrEqualTo(Screen.height));
            }

            var cover = new GameObject("Map control", typeof(RectTransform), typeof(Image));
            var coverRect = (RectTransform)cover.transform;
            coverRect.SetParent(canvas.transform, false);
            coverRect.anchorMin = Vector2.zero; coverRect.anchorMax = Vector2.one;
            coverRect.offsetMin = coverRect.offsetMax = Vector2.zero;
            yield return null;
            yield return null;
            Assert.IsFalse(panel.gameObject.activeInHierarchy, "Interactive UI takes precedence over the map.");
            cover.SetActive(false);
            yield return null;
            yield return null;
            Assert.IsTrue(panel.gameObject.activeInHierarchy);
            target.DescriptionKey = "Unlisted";
            yield return null;
            yield return null;
            Assert.IsFalse(panel.gameObject.activeInHierarchy);
            Assert.IsEmpty(body.text);
        }

        private static IEnumerator OpenIntro()
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/E0Intro.unity", new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
        }

        [UnityTest]
        public IEnumerator OpeningParagraphFadesInHoldsAndFadesOutNaturally()
        {
            yield return OpenIntro();
            var skip = ButtonCalling("SkipOpeningPassage");
            var opening = SceneObject("OpeningPassage").GetComponent<TMP_Text>();
            var sequence = (Component)skip.onClick.GetPersistentTarget(0);
            var next = sequence.GetComponent<TMP_Text>();
            float authoredHold = new UnityEditor.SerializedObject(sequence).FindProperty("openingHoldSeconds").floatValue;
            yield return Await(() => opening.alpha > .01f && opening.alpha < .99f, 3, "Opening text fades in.");
            yield return Await(() => opening.alpha == 1f, 3, "Opening text reaches full opacity.");
            float fullyVisible = Time.unscaledTime;
            yield return Await(() => opening.alpha < .99f && opening.alpha > .01f, authoredHold + 3, "Opening text fades out.");
            Assert.That(Time.unscaledTime - fullyVisible, Is.AtLeast(authoredHold - .1f));
            Assert.IsTrue(skip.gameObject.activeInHierarchy);
            yield return Await(() => !opening.gameObject.activeInHierarchy, 3, "Opening text disappears after reaching zero.");
            Assert.AreEqual(0f, opening.alpha);
            Assert.IsFalse(skip.gameObject.activeInHierarchy);
            yield return Await(() => next.text.Length > 0 && next.alpha > 0 && next.alpha < 1, 5, "The next authored card fades in.");
        }

        [UnityTest]
        public IEnumerator SkipHidesTheOpeningImmediatelyDuringEitherFadeOrHold()
        {
            for (int phase = 0; phase < 3; phase++)
            {
                yield return OpenIntro();
                var skip = ButtonCalling("SkipOpeningPassage");
                var opening = SceneObject("OpeningPassage").GetComponent<TMP_Text>();
                var sequence = (Component)skip.onClick.GetPersistentTarget(0);
                var timing = new UnityEditor.SerializedObject(sequence);
                timing.FindProperty("openingHoldSeconds").floatValue = .5f;
                timing.ApplyModifiedPropertiesWithoutUndo();
                var next = sequence.GetComponent<TMP_Text>();
                if (phase > 0) yield return Await(() => opening.alpha == 1f, 3, "Reached the reading interval.");
                if (phase != 1) yield return Await(() => opening.alpha > .01f && opening.alpha < .99f, 3, "Reached the requested fade.");
                skip.onClick.Invoke();
                Assert.IsFalse(opening.gameObject.activeInHierarchy, "Skip hides the text in the same frame.");
                Assert.AreEqual(0f, opening.alpha);
                Assert.IsFalse(skip.gameObject.activeInHierarchy);
                yield return Await(() => next.text.Length > 0 && next.alpha > 0 && next.alpha < 1, 5, "Skip proceeds to the next card.");
            }
        }

        [UnityTest]
        public IEnumerator AuthoredPauseMenuFreezesTrafficResumesAndReturnsThroughTheIntro()
        {
            yield return ReadApprovalRules();
            yield return TurnWarehouse();
            yield return ExchangeAndSubmit();
            Assert.AreEqual(TutorialStep.TrafficPreview, Session.Step);
            yield return KeyPress(Key.Escape);
            Assert.AreEqual(0f, Time.timeScale);
            float elapsed = Session.Elapsed;
            yield return new WaitForSecondsRealtime(.3f);
            Assert.AreEqual(elapsed, Session.Elapsed);
            Assert.IsFalse(SceneObject("Traffic cinema").activeInHierarchy);
            Assert.IsFalse(SceneObject("Operation hints").activeInHierarchy);
            yield return Click(AtButton(ButtonCalling("ResumeGame")));
            Assert.AreEqual(1f, Time.timeScale);
            Assert.IsTrue(SceneObject("Traffic cinema").activeInHierarchy);
            Assert.IsFalse(SceneObject("Operation hints").activeInHierarchy);
            yield return KeyPress(Key.Escape);
            yield return Click(AtButton(ButtonCalling("QuitToMenu")));
            yield return AwaitScene("Menu", 8);
            var play = ButtonCalling("PlayGame", "StartGameButton");
            yield return Click(AtButton(play));
            yield return AwaitScene("E0Intro", 8);
            var audio = UnityEngine.Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None)
                .Single(source => source.clip && source.clip.name.Contains("proyector16mm"));
            Assert.That(audio.clip.name, Does.Contain("proyector16mm"));
            Assert.IsTrue(audio.isPlaying, "The original projector recording must start with the title cards.");
            var skip = ButtonCalling("SkipOpeningPassage");
            yield return Click(AtButton(skip));
            Assert.IsFalse(skip.gameObject.activeInHierarchy, "The authored skip button advances the opening card.");
            yield return AwaitScene("E0", 45);
            Assert.AreEqual(TutorialStep.OpenCriteria, UnityEngine.Object.FindAnyObjectByType<E0CouncilDesk>().Session.Step);
            Assert.That(SceneObject("Instruction").GetComponent<Text>().text, Does.Contain("Open Assessment"));
        }

        [UnityTest]
        public IEnumerator ClickExchangeAndSubmitUseTheLiveBoard()
        {
            E0Layout map = Session.Board.Layout;
            yield return ReadApprovalRules();
            yield return TurnWarehouse();
            Assert.AreEqual(TutorialStep.ExchangeMarket, Session.Step);
            yield return Click(AtPlot(map.market));
            Assert.AreEqual(map.market, _desk.Selected);
            yield return Click(AtPlot(map.exchangePlot));
            Assert.AreEqual(TutorialStep.Submit, Session.Step);
            yield return Click(AtButton(_desk.Hud.SubmitPlan));
            Assert.AreEqual(TutorialStep.TrafficPreview, Session.Step);
        }
    }
}
#endif

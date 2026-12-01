#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using Mirrorhold.E0;
using Mirrorhold.E1;
using Mirrorhold.Planning;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public sealed class E1DeskTests
{
    private E1MapPreview desk;
    private Keyboard keyboard;
    private Mouse mouse;
    private InputSettings.EditorInputBehaviorInPlayMode routing;
    private InputSettings.BackgroundBehavior focus;
    private string[] previous;
    private E0Command[] commands;
    private static string Pref(E0Command c) => "Cardo.E0.Key."+c;

    [UnitySetUp]
    public IEnumerator StartDesk()
    {
        commands=(E0Command[])Enum.GetValues(typeof(E0Command));
        previous=commands.Select(c=>PlayerPrefs.HasKey(Pref(c))?PlayerPrefs.GetString(Pref(c)):null).ToArray();
        foreach(var c in commands)PlayerPrefs.DeleteKey(Pref(c));
        routing=InputSystem.settings.editorInputBehaviorInPlayMode;
        focus=InputSystem.settings.backgroundBehavior;
        InputSystem.settings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        InputSystem.settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
        keyboard=InputSystem.AddDevice<Keyboard>();
        mouse=InputSystem.AddDevice<Mouse>();
        yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/E1.unity",new LoadSceneParameters(LoadSceneMode.Single));
        yield return null;
        desk=Object.FindAnyObjectByType<E1MapPreview>();
        Assert.NotNull(desk);
    }

    [TearDown]
    public void Cleanup()
    {
        Time.timeScale=1;
        for(int i=0;i<commands.Length;i++)
            if(previous[i]==null)PlayerPrefs.DeleteKey(Pref(commands[i]));else PlayerPrefs.SetString(Pref(commands[i]),previous[i]);
        InputSystem.RemoveDevice(keyboard); InputSystem.RemoveDevice(mouse);
        InputSystem.settings.backgroundBehavior=focus;InputSystem.settings.editorInputBehaviorInPlayMode=routing;
    }

    private IEnumerator Pointer(Vector2 pixel,bool held)
    {
        InputSystem.QueueStateEvent(mouse,new MouseState{position=pixel}.WithButton(MouseButton.Left,held));
        yield return null;yield return null;
    }

    private IEnumerator Key(params Key[] keys)
    {
        InputSystem.QueueStateEvent(keyboard,new KeyboardState(keys));
        yield return null;yield return null;
        InputSystem.QueueStateEvent(keyboard,new KeyboardState());
        yield return null;yield return null;
    }

    // Keep each test's intended cell under the map, away from the HUD, at any Game View resolution.
    private Vector2 Frame(Vector2Int cell,float x=.45f)
    {
        var cam=desk.mapCamera;
        var screen=cam.WorldToScreenPoint(new Vector3(cell.x*10+5,0,cell.y*10+5));
        var pixel=new Vector2(cam.pixelRect.x+cam.pixelRect.width*x,cam.pixelRect.center.y);
        cam.transform.position+=cam.ScreenToWorldPoint(screen)-cam.ScreenToWorldPoint(new Vector3(pixel.x,pixel.y,screen.z));
        return pixel;
    }

    private static Vector2Int Grip(Plot p)=>p.Origin+new Vector2Int((p.Bounds.width-1)/2,(p.Bounds.height-1)/2);
    private IEnumerator Click(Vector2 pixel)
    {
        yield return Pointer(pixel,false);yield return Pointer(pixel,true);yield return Pointer(pixel,false);
    }

    private IEnumerator Select(string id)
    {
        yield return Click(Frame(Grip(desk.Board.Find(id))));
        Assert.AreEqual(id,desk.Selected,id);
    }

    private IEnumerator Drag(Vector2Int from,Vector2Int to)
    {
        var start=Frame(from,.34f);
        yield return Pointer(start,false);yield return Pointer(start,true);
        var end=Frame(to,.63f);
        yield return Pointer(end,true);yield return Pointer(end,false);
    }

    private static string VerifyOccupancy(DistrictBoard board)
    {
        int expected=0,observed=0;
        foreach(var p in board.Plots)
        {
            expected+=p.Bounds.width*p.Bounds.height;
            foreach(var c in p.Bounds.allPositionsWithin)
                if(board.At(c)!=p || board.StreetAt(c)!=Street.None)return p.Id+" at "+c;
        }
        foreach(var c in board.Extent.allPositionsWithin)if(board.At(c)!=null)observed++;
        return expected==observed?null:"Orphan occupancy";
    }

    private Vector2Int Clearing(Plot p)
    {
        var trial = new DistrictBoard(desk.Board.Layout);
        Vector2Int size = p.Bounds.size;
        foreach(var c in desk.Board.Extent.allPositionsWithin)
        {
            var current=new RectInt(c,size);
            var rotated=new RectInt(c,new Vector2Int(size.y,size.x));
            if (!Empty(current) || !Empty(rotated) || !trial.TryMove(p.Id, c, out _)) continue;
            if (trial.Plots.Any(other => other.Id != p.Id && trial.CanSwap(p.Id, other.Id, out _, true)))
                return c;
        }
        throw new AssertionException("No staging area for "+p.Id);
    }

    private bool Empty(RectInt bounds)
    {
        foreach(var cell in bounds.allPositionsWithin)
            if(!desk.Board.Extent.Contains(cell) || desk.Board.At(cell)!=null || desk.Board.StreetAt(cell)!=Street.None)return false;
        return true;
    }

    [UnityTest]
    public IEnumerator SeparatedSurfaceAcceptsMoveTurnAndExchangeAboveTheUndergroundFootprints()
    {
        var surface = desk.surface.transform;
        Vector2 Upper(Vector2Int c) => desk.mapCamera.WorldToScreenPoint(surface.TransformPoint(new Vector3(c.x * 10f + 5f, 0, c.y * 10f + 5f)));
        yield return Key(UnityEngine.InputSystem.Key.LeftShift);
        yield return Key(UnityEngine.InputSystem.Key.LeftShift);
        yield return new WaitForSeconds(.55f);
        Assert.AreEqual(MapLayer.Separated, desk.Layer);
        var garage = desk.Board.Find("garage");
        var clinic = desk.Board.Find("clinic");
        var model = surface.GetComponentsInChildren<E1Parcel>().Single(parcel => parcel.id == garage.Id);
        var start = garage.Origin;
        yield return Click(Upper(Grip(garage)));
        Assert.AreEqual(garage.Id, desk.Selected);
        int oldTurns = garage.Turns;
        yield return Key(UnityEngine.InputSystem.Key.E);
        Assert.AreEqual((oldTurns + 1) % 4, garage.Turns);
        Assert.That(model.transform.position.y, Is.EqualTo(surface.position.y).Within(.01f));
        Assert.That(model.undergroundFootprint.position.y, Is.EqualTo(desk.underground.transform.position.y).Within(.01f));
        var site = new Vector2Int(6, 4);
        Assert.IsTrue(desk.Board.CanMove(garage.Id, site, out string reason), reason);
        var grip = Grip(garage) - garage.Origin;
        yield return Pointer(Upper(start + grip), true);
        yield return Pointer(Upper(site + grip), true);
        yield return Pointer(Upper(site + grip), false);
        Assert.AreEqual(site, garage.Origin);
        var course = clinic.Origin;
        yield return Pointer(Upper(Grip(garage)), true);
        yield return Pointer(Upper(Grip(clinic)), true);
        yield return Pointer(Upper(Grip(clinic)), false);
        Assert.AreEqual(course, garage.Origin);
        Assert.AreEqual(site, clinic.Origin);
        Assert.That(model.transform.position.y, Is.EqualTo(surface.position.y).Within(.01f));
        Assert.That(model.undergroundFootprint.position.y, Is.EqualTo(desk.underground.transform.position.y).Within(.01f));
        yield return Key(UnityEngine.InputSystem.Key.LeftShift);
        Assert.AreEqual(MapLayer.Outer, desk.Layer);
        Assert.AreEqual(course, garage.Origin);
        Assert.That(model.transform.position.y, Is.EqualTo(0f).Within(.01f));
        Assert.IsNull(VerifyOccupancy(desk.Board));
    }

    [UnityTest]
    public IEnumerator EveryParcelMovesRotatesAndExchangesThroughPlayerInput()
    {
        Assert.AreEqual(18,desk.Board.Plots.Count());
        foreach(var plot in desk.Board.Plots.ToArray())
        {
            var old=plot.Origin;
            var to=Clearing(plot);var grab=Grip(plot)-old;
            yield return Drag(old+grab,to+grab);
            Assert.AreEqual(to,plot.Origin,"Move "+plot.Id);
            Assert.AreEqual(plot.Id,desk.Selected);
            foreach (int expected in new[] {1, 2, 3, 0})
            {
                yield return Key(UnityEngine.InputSystem.Key.E);
                Assert.AreEqual(expected, plot.Turns, "Clockwise " + plot.Id);
                Assert.That(VerifyOccupancy(desk.Board), Is.Null);
            }
            yield return Key(UnityEngine.InputSystem.Key.Q);
            Assert.AreEqual(3, plot.Turns, "Counterclockwise " + plot.Id);
            yield return Key(UnityEngine.InputSystem.Key.E);
            Assert.AreEqual(0, plot.Turns);
            var view = desk.surface.GetComponentsInChildren<E1Parcel>().Single(parcel => parcel.id == plot.Id);
            float deadline = Time.realtimeSinceStartup + 2f;
            while (Quaternion.Angle(view.transform.rotation, Quaternion.identity) > .02f && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.LessOrEqual(Quaternion.Angle(view.transform.rotation, Quaternion.identity), .02f, "Visual rotation " + plot.Id);
            var partner=desk.Board.Plots.FirstOrDefault(p=>p!=plot && desk.Board.CanSwap(plot.Id,p.Id,out _,true));
            Assert.NotNull(partner,"Available legal exchange for "+plot.Id);
            var their=partner.Origin;
            yield return Click(Frame(Grip(partner)));
            Assert.AreEqual(their,plot.Origin,"Exchange "+plot.Id+" with "+partner.Id);
            Assert.AreEqual(to,partner.Origin);
            Assert.That(VerifyOccupancy(desk.Board),Is.Null);
            // Restore the fixture between independent cases after inspecting the real input result.
            Assert.IsTrue(desk.Board.TrySwap(plot.Id,partner.Id,out _,true));
            Assert.IsTrue(desk.Board.TryMove(plot.Id,old,out _));
            foreach(var parcel in desk.surface.GetComponentsInChildren<E1Parcel>())parcel.ApplyPose(desk.Board.Find(parcel.id),false);
            Physics.SyncTransforms();
        }
    }

    private GameObject Obj(string name)=>SceneManager.GetActiveScene().GetRootGameObjects()
        .SelectMany(g=>g.GetComponentsInChildren<Transform>(true)).Single(t=>t.name==name).gameObject;

    private static Vector2 AtButton(Button b)
    {
        var r=(RectTransform)b.transform;return RectTransformUtility.WorldToScreenPoint(null,r.TransformPoint(r.rect.center));
    }

    [UnityTest]
    public IEnumerator ApprovalTrafficUndergroundAndReplayUseTheEditedLayout()
    {
        var hud=desk.GetComponent<E0DeskHud>();
        var tab=Obj("Approval criteria").GetComponent<Button>();
        yield return Click(AtButton(tab));yield return new WaitForSecondsRealtime(.32f);
        Assert.IsTrue(Obj("Approval drawer").activeInHierarchy);
        yield return Click(AtButton(tab));yield return new WaitForSecondsRealtime(.32f);
        Assert.IsFalse(hud.SubmitPlan.interactable);
        yield return Select("warehouse");
        yield return Key(UnityEngine.InputSystem.Key.E);
        Assert.IsTrue(desk.Approval.Transport);
        yield return Key(UnityEngine.InputSystem.Key.Q);
        Assert.IsFalse(desk.Approval.Transport);
        yield return Key(UnityEngine.InputSystem.Key.E);
        var market=desk.Board.Find("market");var pad=desk.Board.Find("market-pad");
        var dest=pad.Origin;
        yield return Drag(Grip(market),Grip(pad));
        Assert.AreEqual(dest,market.Origin);
        Assert.IsTrue(desk.Approval.Approved && desk.Approval.Service && desk.Approval.Drainage);
        yield return Click(AtButton(hud.SubmitPlan));
        Assert.IsTrue(desk.IsTraffic);
        foreach (var site in desk.Board.Layout.throughRoute.Concat(desk.Board.Layout.turningRoute))
        {
            var point = desk.mapCamera.WorldToViewportPoint(new Vector3(site.x * 10f + 5f, 0f, site.z * 10f + 5f));
            Assert.That(point.x, Is.InRange(.05f, .95f));
            Assert.That(point.y, Is.InRange(.05f, .95f));
        }
        Assert.IsTrue(Obj("Traffic cinema").activeInHierarchy);
        yield return new WaitForSeconds(E0Session.TrafficSeconds+.3f);
        Assert.IsTrue(desk.Submitted);
        Assert.AreEqual(MapLayer.Outer, desk.Layer);
        yield return Key(UnityEngine.InputSystem.Key.LeftShift);
        Assert.IsTrue(desk.IsUnderground);
        yield return Key(UnityEngine.InputSystem.Key.RightShift);
        Assert.AreEqual(MapLayer.Separated, desk.Layer);
        Assert.IsTrue(desk.surface.activeSelf && desk.underground.activeSelf);
        Assert.IsFalse(hud.SubmitPlan.gameObject.activeSelf);
        Assert.NotNull(desk.surface.transform.Find("Map coordinates/R"));
        Assert.NotNull(desk.underground.transform.Find("Map coordinates/R"));
        Assert.NotNull(desk.underground.transform.Find("Subsoil"));
        yield return new WaitForSeconds(.45f);
        float rise = desk.surface.transform.position.y - desk.underground.transform.position.y;
        Assert.Greater(rise, desk.Board.Extent.height * 10f * .45f);
        Assert.That(desk.mapCamera.transform.eulerAngles.x, Is.EqualTo(35f).Within(.1f));
        Assert.Greater(Vector3.Dot(desk.mapCamera.transform.right, desk.surface.transform.right), .9999f);
        Assert.Greater(Vector3.Dot(desk.mapCamera.transform.up, desk.surface.transform.forward), 0f);
        yield return Key(UnityEngine.InputSystem.Key.LeftShift);
        Assert.AreEqual(MapLayer.Outer, desk.Layer);
        yield return Key(UnityEngine.InputSystem.Key.LeftShift);
        yield return Key(UnityEngine.InputSystem.Key.LeftShift);
        yield return Click(AtButton(hud.Secondary));
        Assert.IsFalse(desk.Submitted);
        Assert.AreEqual(MapLayer.Outer, desk.Layer);
        Assert.IsFalse(desk.underground.activeSelf);
        Assert.AreEqual(0,desk.Board.Find("warehouse").Turns);
        Assert.AreEqual(new Vector2Int(6,1),desk.Board.Find("market").Origin);
    }

    [UnityTest]
    public IEnumerator DistrictArtMatchesThePlayableFootprints()
    {
        var ground = desk.surface.transform.Find("E1LaunchGround");
        var scenery = desk.surface.transform.Find("E0SurfaceLandmarks");
        Assert.NotNull(ground);
        Assert.NotNull(scenery);
        Assert.IsNull(ground.Find(E0DistrictView.GroundCoverName), "E1 has a continuous street bed.");
        var groundMesh = ground.GetComponent<MeshRenderer>();
        Assert.AreEqual("texture main", groundMesh.sharedMaterial.GetTexture("_BaseMap").name);
        Assert.That(groundMesh.bounds.size.x, Is.EqualTo(desk.Board.Extent.width * 10f).Within(.01f));
        Assert.That(groundMesh.bounds.max.y, Is.EqualTo(-.025f).Within(.01f));
        Assert.IsEmpty(scenery.GetComponentsInChildren<Collider>(true));
        var planting = scenery.Find("E0DryTreePlanting");
        var industrial = scenery.Cast<Transform>().Where(prop => prop != planting).ToArray();
        Assert.AreEqual(4, industrial.Length);
        foreach (var prop in industrial)
        {
            var renderer = prop.GetComponentInChildren<MeshRenderer>();
            Assert.IsFalse(renderer.forceRenderingOff, prop.name);
            Assert.AreEqual("DistrictIndustrialPalette", renderer.sharedMaterial.GetTexture("_BaseMap").name);
        }
        foreach (var parcel in desk.surface.GetComponentsInChildren<E1Parcel>())
        {
            var plate = parcel.transform.Find("Parcel foundation");
            Assert.NotNull(plate, parcel.id);
            Assert.IsTrue(plate.GetComponent<MeshRenderer>().enabled);
            var gate = parcel.transform.Find("Vehicle entrance/Threshold");
            Assert.AreEqual(desk.Board.Find(parcel.id).HasEntrance, gate != null, parcel.id);
        }
        var trees = planting.GetComponentsInChildren<MeshRenderer>().Where(mesh => !mesh.forceRenderingOff).ToArray();
        Assert.That(trees.Select(tree => tree.GetComponent<MeshFilter>().sharedMesh).Distinct().Count(), Is.EqualTo(2));
        var home = desk.Board.Find("homes-small");
        var oldOrigin = home.Origin;
        var grip = Grip(home) - oldOrigin;
        foreach (var tree in trees)
        {
            var center = tree.bounds.center;
            var origin = new Vector2Int(Mathf.FloorToInt(center.x / 10f), Mathf.FloorToInt(center.z / 10f));
            if (!desk.Board.CanMove(home.Id, origin, out _)) continue;
            yield return Drag(oldOrigin + grip, origin + grip);
            Assert.AreEqual(origin, home.Origin);
            Assert.IsTrue(tree.forceRenderingOff, "The house must clear vegetation from its footprint.");
            yield return Drag(origin + grip, oldOrigin + grip);
            Assert.AreEqual(oldOrigin, home.Origin);
            Assert.IsFalse(tree.forceRenderingOff, "The tree must return when the cell is free.");
            yield break;
        }
        Assert.Fail("Expected a roadside planting that a movable parcel can occupy.");
    }

    [UnityTest]
    public IEnumerator CollisionRejectionPauseSettingsCameraAndHover()
    {
        var home=desk.Board.Find("homes-a");var origin=home.Origin;
        var size=desk.mapCamera.orthographicSize;
        var cam=desk.mapCamera.transform.position;
        yield return Key(UnityEngine.InputSystem.Key.W);
        Vector3 pan = desk.mapCamera.transform.position - cam;
        Assert.Greater(pan.magnitude, 0);
        Assert.Less(Vector3.Angle(pan, Vector3.ProjectOnPlane(desk.mapCamera.transform.forward, Vector3.up)), .1f);
        yield return Key(UnityEngine.InputSystem.Key.LeftCtrl,UnityEngine.InputSystem.Key.Equals);
        Assert.Less(desk.mapCamera.orthographicSize,size);
        yield return Select("homes-a");
        Assert.That(Obj("Building title").GetComponent<Text>().text,Does.Contain("Housing"));
        yield return Drag(Grip(home),new Vector2Int(5,7));
        Assert.AreEqual(origin,home.Origin);
        yield return Key(UnityEngine.InputSystem.Key.Escape);
        Assert.AreEqual(0f,Time.timeScale);
        Assert.IsTrue(Obj("PauseMenu").activeInHierarchy);
        yield return Key(UnityEngine.InputSystem.Key.E);
        Assert.AreEqual(0,home.Turns);
        yield return Click(AtButton(Obj("SettingsButton").GetComponent<Button>()));
        yield return new WaitForSecondsRealtime(1f);
        Assert.IsTrue(Obj("SoundPage").activeInHierarchy);
        var btn=Obj("Settings Menu").GetComponentsInChildren<Button>(true).First(b=>b.name.ToLowerInvariant().Contains("control") && b.gameObject.activeInHierarchy);
        yield return Click(AtButton(btn));yield return new WaitForSecondsRealtime(.6f);
        Assert.IsTrue(Obj("ControlsPage").activeInHierarchy);
        yield return Key(UnityEngine.InputSystem.Key.Escape);yield return new WaitForSecondsRealtime(1f);
        yield return Key(UnityEngine.InputSystem.Key.Escape);
        Assert.AreEqual(1f,Time.timeScale);
        Assert.That(VerifyOccupancy(desk.Board),Is.Null);
    }
}
#endif

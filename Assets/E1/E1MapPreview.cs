using System.Collections.Generic;
using Mirrorhold.BuildingDescriptions;
using Mirrorhold.E0;
using Mirrorhold.Planning;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Mirrorhold.E1
{
    public sealed class E1MapPreview : MonoBehaviour, IPlanningControls
    {
        public Camera mapCamera;
        public GameObject surface, underground;
        [SerializeField] private Transform surveyGrid, surfaceLandmarks;
        [SerializeField] private Material surveyMaterial;
        [SerializeField] private MapLayerView layerViewPrefab;
        [SerializeField] private TextAsset layout;
        [SerializeField] private InputActionAsset actions;
        [SerializeField] private ApprovalProfile approvalProfile;
        [SerializeField] private ApprovalSidebar sidebarPrefab;
        [SerializeField] private BuildingHoverTooltip descriptionPrefab;
        [SerializeField] private GameObject cinemaBars;
        [SerializeField] private Font regularFont;
        [SerializeField] private PlacementRecordings sounds;
        [SerializeField] private Material outlineMaterial;
        [SerializeField] private Transform throughVehicle, turningVehicle;

        public E0KeyBindings KeyBindings { get; private set; }
        public DistrictBoard Board { get; private set; }
        public string Selected { get; private set; }
        public SurfaceApproval Approval => PlanReview.Surface(Board, approvalProfile);
        public MapLayer Layer => layers.Mode;
        public bool IsUnderground => Layer == MapLayer.Inner;
        private MapLayerView layers;
        private DistrictSurveyArtwork survey;
        private DistrictScenery scenery;
        public bool IsTraffic { get; private set; }
        public bool Submitted { get; private set; }

        private readonly Dictionary<string, E1Parcel> plots = new Dictionary<string, E1Parcel>();
        private E0Layout map;
        private DistrictSaveStore previewStore;
        private E0DeskHud hud;
        private Canvas canvas;
        private AudioSource speaker;
        private InputActionMap player;
        private InputAction move, rotate, click, point;
        private LineRenderer selectedFrame, cellFrame, dropFrame;
        private Vector3 homeCamera, beforeTraffic;
        private Vector2Int screen;
        private int zoom;
        private float elapsed;
        private bool paused, dragging;
        private string pressed, feedback;
        private Vector2 pressPosition;
        private Vector2Int grip;

        private void Awake()
        {
            map = E0Layout.Read(layout);
            foreach (var view in surface.GetComponentsInChildren<E1Parcel>(true))
                plots.Add(view.id, view);
            foreach (var definition in map.buildings)
                plots[definition.id].ReadStartingPose(definition);
            Board = new DistrictBoard(map);
            layers = Instantiate(layerViewPrefab, transform, false);
            foreach (var plot in Board.Plots)
                plots[plot.Id].Bind(plot, layers);
            player = actions.FindActionMap("Player", true).Clone();
            move = player["Move"];
            rotate = player["Rotate"];
            click = actions.FindAction("UI/Click", true).Clone();
            point = actions.FindAction("UI/Point", true).Clone();
            KeyBindings = new E0KeyBindings(player);
            move.Enable(); rotate.Enable(); click.Enable(); point.Enable();
            AttachSurveyArtwork();
            layers.ReadKeyboard = false;
            layers.Bind(surface.transform, underground.transform, mapCamera, E0DeskHud.LayerComparisonArea);
            hud = gameObject.AddComponent<E0DeskHud>();
            hud.Initialize(Submit, Replay, null, cinemaBars, regularFont, sidebarPrefab, approvalProfile, "Replay E1");
            previewStore = DistrictSaveStore.Open(true);
            hud.BindNotebook(descriptionPrefab ? descriptionPrefab.Catalog : null, SavePreview, LoadPreview);
            hud.SetLayerSwitch(ToggleLayer);
            canvas = hud.HoverArea.GetComponentInParent<Canvas>();
            Instantiate(descriptionPrefab, hud.HoverArea, false).SetMapPicker(mapCamera, HoverKey);
            selectedFrame = Frame("Selected footprint", new Color(.96f,.75f,.24f), .40f);
            cellFrame = Frame("Grid cursor", new Color(.86f,.91f,.84f), .15f);
            dropFrame = Frame("Placement preview", Color.white, .42f);
            speaker = gameObject.AddComponent<AudioSource>();
            speaker.playOnAwake = false;
            homeCamera = mapCamera.transform.position;
            throughVehicle.gameObject.SetActive(false);
            turningVehicle.gameObject.SetActive(false);
            KeyBindings.Changed += Refresh;
            FitCamera();
            ShowUnderground(false);
        }

        private void AttachSurveyArtwork()
        {
            // The original drafting grid remains available in the editor. During play each layer
            // owns its survey marks so the underground can be seen independently of the surface.
            foreach (Transform child in surveyGrid) child.gameObject.SetActive(false);
            survey = new DistrictSurveyArtwork(surveyMaterial, regularFont);
            survey.Draw(surface.transform, Board.Extent, 10f, false);
            survey.Draw(underground.transform, Board.Extent, 10f, true);
            scenery = new DistrictScenery(surfaceLandmarks, 10f);
            foreach (var plot in Board.Plots)
            {
                var parcel = plots[plot.Id];
                var basePlate = DistrictSurveyArtwork.Box("Parcel foundation", parcel.transform, Vector3.zero, Vector3.one, surveyMaterial);
                DistrictSurveyArtwork.FitFoundation(basePlate, plot, 10f);
                if (plot.HasEntrance)
                    DistrictSurveyArtwork.Entrance(plot, parcel.transform, 10f, survey.Tint(DistrictSurveyArtwork.EntranceColor));
                if (!parcel.undergroundFootprint) continue;
                var ink = survey.Tint(plot.Definition.reinforced ? "#695C56" : "#53615E");
                foreach (var fill in parcel.undergroundFootprint.GetComponentsInChildren<MeshFilter>(true))
                    fill.GetComponent<MeshRenderer>().sharedMaterial = ink;
            }
        }

        private void OnDestroy()
        {
            survey?.Dispose();
            if (KeyBindings == null) return;
            KeyBindings.Changed -= Refresh;
            KeyBindings.Dispose();
            player.Dispose(); click.Dispose(); point.Dispose();
        }

        public void SetPaused(bool value)
        {
            paused = value;
            CancelGesture();
            canvas.gameObject.SetActive(!value);
            Refresh();
        }

        public void FitCamera()
        {
            screen = new Vector2Int(Screen.width, Screen.height);
            if (Layer == MapLayer.Separated) return;
            mapCamera.rect = IsTraffic ? new Rect(0,0,1,1) : E0DeskHud.MapViewport;
            if (IsTraffic)
            {
                mapCamera.orthographicSize = DistrictFraming.Fit(mapCamera, TrafficArea().extents, 14f);
                return;
            }
            var halfSize = new Vector3(map.width * 5f, 5f, map.depth * 5f);
            mapCamera.orthographicSize = DistrictFraming.Fit(mapCamera, halfSize, 9f) / Mathf.Pow(1.2f, zoom);
        }

        private Bounds TrafficArea() => DistrictFraming.TrafficArea(map,
            cell => new Vector3(cell.x * 10f + 5f, 0f, cell.y * 10f + 5f));

        private void Update()
        {
            if (paused) return;
            if (screen.x != Screen.width || screen.y != Screen.height) FitCamera();
            if (KeyBindings.Pressed(E0Command.Pause)) { CancelGesture(); return; }
            if (hud.NotebookOpen) { cellFrame.enabled = false; return; }
            if (IsTraffic)
            {
                elapsed += Time.deltaTime;
                Drive(throughVehicle, map.throughRoute, elapsed / (E0Session.TrafficSeconds*.48f));
                Drive(turningVehicle, map.turningRoute, (elapsed/E0Session.TrafficSeconds-.49f)/.51f);
                if (elapsed >= E0Session.TrafficSeconds) FinishTraffic();
                return;
            }
            var keys = Keyboard.current;
            bool ctrl = keys != null && (keys.leftCtrlKey.isPressed || keys.rightCtrlKey.isPressed);
            if (ctrl)
            {
                int step = (KeyBindings.Pressed(E0Command.ZoomIn) ? 1 : 0) - (KeyBindings.Pressed(E0Command.ZoomOut) ? 1 : 0);
                if (Layer == MapLayer.Separated) layers.Zoom(step);
                else if (step != 0) { zoom = Mathf.Clamp(zoom+step,-4,6); FitCamera(); }
            }
            else if (MapLayerView.ShiftPressed()) ToggleLayer();
            if (Layer != MapLayer.Separated)
            {
                Vector2 pan = move.ReadValue<Vector2>();
                Vector3 right = mapCamera.transform.right;
                Vector3 forward = Vector3.Cross(right, Vector3.up);
                mapCamera.transform.position += (right * pan.x + forward * pan.y) * (mapCamera.orthographicSize * Time.deltaTime);
            }
            if (IsUnderground) return;
            if (!dragging)
            {
                int turn = GridRotation.PressedTurn(rotate);
                if (turn != 0 && Selected != null) Turn(turn);
            }
            PointerInput(point.ReadValue<Vector2>());
        }

        private bool IsOnMap(Vector2 position) => mapCamera.pixelRect.Contains(position) && !hud.BlocksMapPointer(position);

        private Vector2Int Ground(Vector2 position)
        {
            if (!layers.TrySurfacePoint(position, Vector3.zero, Vector3.up, out var world))
                return new Vector2Int(-1, -1);
            return new Vector2Int(Mathf.FloorToInt(world.x/10f), Mathf.FloorToInt(world.z/10f));
        }

        private Plot Pick(Vector2 pos)
        {
            if (Physics.Raycast(mapCamera.ScreenPointToRay(pos),out var hit,mapCamera.farClipPlane))
            {
                var view = hit.collider.GetComponentInParent<E1Parcel>();
                if (view) return Board.Find(view.id);
            }
            return Board.At(Ground(pos));
        }

        private string HoverKey(Vector2 pos) =>
            paused || dragging || IsTraffic || !MapLayerView.ShowsSurface(Layer) || !IsOnMap(pos) ? null : Pick(pos)?.Definition.use;

        private void PointerInput(Vector2 pos)
        {
            bool onMap = IsOnMap(pos);
            Vector2Int cell = Ground(pos);
            Draw(cellFrame, new RectInt(cell,Vector2Int.one), onMap && Board.Extent.Contains(cell) && !dragging, .48f);
            if (click.WasPressedThisFrame())
            {
                pressed = onMap ? Pick(pos)?.Id : null;
                pressPosition = pos;
                if (pressed != null)
                {
                    Plot plot = Board.Find(pressed);
                    var offset = cell - plot.Origin;
                    grip = Vector2Int.Max(Vector2Int.zero, Vector2Int.Min(offset,plot.Bounds.size-Vector2Int.one));
                }
            }
            if (!dragging && pressed != null && (pos-pressPosition).sqrMagnitude >= 16f)
            {
                Select(pressed);
                dragging = true;
                plots[pressed].ApplyPose(Board.Find(pressed), true);
                Play(sounds.pickup);
            }
            if (dragging)
            {
                var target = Board.At(cell);
                bool swap = target != null && target.Id != pressed;
                RectInt candidate = new RectInt(swap ? target.Origin : cell-grip, Board.Find(pressed).Bounds.size);
                bool valid = onMap && (swap ? Board.CanSwap(pressed,target.Id,out _,true) : Board.CanMove(pressed,candidate.min,out _));
                Color tint = valid ? new Color(.34f,.84f,.48f) : new Color(.90f,.30f,.22f);
                dropFrame.startColor = dropFrame.endColor = tint;
                Draw(dropFrame,candidate,onMap,.65f);
            }
            if (!click.WasReleasedThisFrame()) return;
            string source = pressed;
            if (dragging)
            {
                CancelGesture();
                if (onMap) Drop(source,cell);
                return;
            }
            pressed = null;
            if (!onMap) return;
            string hit = Pick(pos)?.Id;
            if (source != hit) return;
            if (Selected != null && hit != null && Selected != hit) Exchange(Selected,hit);
            else Select(Selected == hit ? null : hit);
        }

        private void Select(string id)
        {
            Selected = id;
            feedback = id == null ? null : Board.Find(id).Definition.label + " selected.";
            Refresh();
        }

        private void Turn(int direction)
        {
            if (plots[Selected].TryTurn(Board,direction,out feedback))
            {
                Submitted = false;
                Play(sounds.rotation);
                feedback = Board.Find(Selected).Definition.label + " rotated.";
            }
            Refresh();
        }

        private void Drop(string source,Vector2Int cell)
        {
            Plot target = Board.At(cell);
            if (target != null && target.Id != source) { Exchange(source,target.Id); return; }
            if (Board.TryMove(source,cell-grip,out feedback))
            {
                Submitted = false;
                plots[source].ApplyPose(Board.Find(source),false);
                Play(sounds.drop);
                feedback = Board.Find(source).Definition.label + " placed.";
            }
            Refresh();
        }

        private void Exchange(string a,string b)
        {
            if (Board.TrySwap(a,b,out feedback,true))
            {
                Submitted = false;
                plots[a].ApplyPose(Board.Find(a),false);
                plots[b].ApplyPose(Board.Find(b),false);
                Play(sounds.drop);
                feedback = Board.Find(a).Definition.label + " exchanged with " + Board.Find(b).Definition.label + ".";
                Selected = null;
            }
            Physics.SyncTransforms();
            Refresh();
        }

        private void CancelGesture()
        {
            if (dragging && pressed != null) plots[pressed].ApplyPose(Board.Find(pressed),false);
            dragging = false; pressed = null;
            if (dropFrame) dropFrame.enabled = false;
            if (cellFrame) cellFrame.enabled = false;
        }

        public void ToggleLayer() => ShowLayer(MapLayerView.Next(Layer));
        public void ShowUnderground(bool show) => ShowLayer(show ? MapLayer.Inner : MapLayer.Outer);

        private void ShowLayer(MapLayer mode)
        {
            if (paused || IsTraffic) return;
            CancelGesture();
            layers.Show(mode);
            FitCamera();
            feedback = null;
            Refresh();
        }

        public void SavePreview()
        {
            if (IsTraffic || paused) return;
            var data = new DistrictCheckpoint { previewMap = "E1", previewApproved = Submitted, selected = Selected,
                layer = Layer, zoom = zoom, plots = Board.CapturePlots() };
            bool ok = previewStore.Save(data, out feedback);
            hud.ShowSaveResult(ok);
            Refresh();
        }

        public void LoadPreview()
        {
            if (IsTraffic || paused) return;
            DistrictCheckpoint saved = null;
            if (!previewStore.TryRead(data => {
                if (data.previewMap != "E1" || !System.Enum.IsDefined(typeof(MapLayer),data.layer) || !Board.RestorePlots(data.plots)) return false;
                saved = data;
                return true;
            }))
            {
                feedback = "There is no readable E1 plan in this notebook.";
                hud.CloseNotebook();
                Refresh();
                return;
            }
            CancelGesture();
            layers.Show(MapLayer.Outer);
            foreach (var plot in Board.Plots) plots[plot.Id].Bind(plot, layers);
            Selected = Board.TryFind(saved.selected,out _) && MapLayerView.ShowsSurface(saved.layer) ? saved.selected : null;
            Submitted = saved.previewApproved;
            zoom = Mathf.Clamp(saved.zoom, -4, 6);
            hud.CloseNotebook();
            ShowLayer(saved.layer);
            feedback = "E1 plan restored.";
            Refresh();
        }

        private void Submit()
        {
            if (paused || IsTraffic || Layer != MapLayer.Outer || !Approval.Approved) return;
            CancelGesture();
            Selected = null;
            Submitted = true; IsTraffic = true; elapsed = 0;
            hud.CloseNotebook();
            hud.ResetDrawer();
            beforeTraffic = mapCamera.transform.position;
            Vector3 focus = TrafficArea().center;
            mapCamera.transform.position = focus - mapCamera.transform.forward * 212f;
            FitCamera();
            throughVehicle.gameObject.SetActive(true); turningVehicle.gameObject.SetActive(true);
            Drive(throughVehicle,map.throughRoute,0); Drive(turningVehicle,map.turningRoute,0);
            Refresh();
        }

        private static void Drive(Transform vehicle,Site[] route,float fraction)
        {
            float segment = Mathf.Clamp01(fraction)*(route.Length-1);
            int i = Mathf.Min(Mathf.FloorToInt(segment),route.Length-2);
            var a = (Vector2)route[i].Cell + Vector2.one*.5f;
            var b = (Vector2)route[i+1].Cell + Vector2.one*.5f;
            var at = Vector2.Lerp(a,b,segment-i)*10f;
            vehicle.position = new Vector3(at.x,.45f,at.y);
            vehicle.rotation = Quaternion.LookRotation(new Vector3(b.x-a.x,0,b.y-a.y));
        }

        private void FinishTraffic()
        {
            IsTraffic = false;
            throughVehicle.gameObject.SetActive(false); turningVehicle.gameObject.SetActive(false);
            mapCamera.transform.position = beforeTraffic;
            ShowLayer(MapLayer.Outer);
        }

        private void Replay()
        {
            if (paused || IsTraffic) return;
            CancelGesture();
            layers.Show(MapLayer.Outer);
            Board = new DistrictBoard(map);
            foreach(var plot in Board.Plots) plots[plot.Id].Bind(plot, layers);
            Selected = null; Submitted = false; zoom = 0;
            mapCamera.transform.position = homeCamera;
            hud.ResetDrawer(); FitCamera(); ShowUnderground(false);
        }

        private void Play(AudioClip clip)
        {
            if (clip && speaker) speaker.PlayOneShot(clip, PlayerPrefs.GetFloat("Cardo.Audio.Effects", 1f));
        }

        private void Refresh()
        {
            scenery.Refresh(Board);
            DistrictArtwork.RefreshRoads(Board, surface.transform.Find("Streets"), 10f);
            var approval = Approval;
            bool canEdit = MapLayerView.ShowsSurface(Layer) && !IsTraffic;
            hud.PresentBoard(approval,Layer,IsTraffic,canEdit,feedback,KeyBindings);
            string title, prompt;
            if (Layer == MapLayer.Separated)
            {
                title = Selected == null ? "Plan the upper district" : Board.Find(Selected).Definition.label;
                prompt = $"Select an upper building. {KeyBindings.Label(E0Command.RotateLeft)} / {KeyBindings.Label(E0Command.RotateRight)} rotate it. Drag to move or exchange. " + MapLayerView.NextHint(Layer);
            }
            else if (IsUnderground)
            {
                title = "Underground survey";
                prompt = PlanReview.ExposedGarageCell(Board).HasValue ? "The garage covers the damaged reach at K9." : "The garage footprint clears the damaged reach at K9.";
                prompt += " " + MapLayerView.NextHint(Layer);
            }
            else
            {
                title = Selected == null ? "Review the district plan" : Board.Find(Selected).Definition.label;
                prompt = Selected == null ? "Select a building to rotate it. Drag to move or exchange. " + MapLayerView.NextHint(Layer) :
                    $"Tap {KeyBindings.Label(E0Command.RotateLeft)} / {KeyBindings.Label(E0Command.RotateRight)} to rotate. Select another building to exchange, or drag to an empty footprint.";
            }
            hud.SetInstructions(title,prompt,Layer == MapLayer.Outer && canEdit,approval.Approved,Submitted && !IsTraffic);
            if (Selected != null) Draw(selectedFrame,Board.Find(Selected).Bounds,!paused && canEdit,.56f);
            else selectedFrame.enabled = false;
        }

        private LineRenderer Frame(string name,Color color,float width)
        {
            var go = new GameObject(name);
            go.transform.SetParent(surface.transform,false);
            var line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.sharedMaterial = outlineMaterial; line.loop = true; line.positionCount = 4;
            line.startColor = line.endColor = color; line.startWidth = line.endWidth = width; line.enabled = false;
            return line;
        }

        private static void Draw(LineRenderer line,RectInt area,bool visible,float height)
        {
            line.enabled = visible;
            if (!visible) return;
            line.SetPosition(0,new Vector3(area.xMin*10,height,area.yMin*10));
            line.SetPosition(1,new Vector3(area.xMax*10,height,area.yMin*10));
            line.SetPosition(2,new Vector3(area.xMax*10,height,area.yMax*10));
            line.SetPosition(3,new Vector3(area.xMin*10,height,area.yMax*10));
        }
    }
}

using Mirrorhold.BuildingDescriptions;
using Mirrorhold.Planning;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Mirrorhold.E0
{
    public sealed class E0CouncilDesk : MonoBehaviour, IPlanningControls
    {
        [SerializeField]
        private Grid districtGrid;
        [SerializeField]
        private Camera planCamera;
        [SerializeField]
        private GameObject selectorObject;
        [SerializeField] private GameObject gridCursor;
        [SerializeField] private GameObject buildingPrefab;
        [SerializeField] private Transform surfaceLandmarks;
        [SerializeField] private Transform surfaceGround;
        [SerializeField] private MapLayerView layerViewPrefab;
        [SerializeField] private GameObject cinemaBarsPrefab;
        [SerializeField] private ApprovalProfile approvalProfile;
        [SerializeField] private ApprovalSidebar approvalSidebar;
        [SerializeField] private Font regularFont;
        [SerializeField] private BuildingHoverTooltip buildingHoverPrefab;
        [SerializeField] private PlacementRecordings placementAudio;
        [SerializeField]
        private TextAsset districtLayout;
        [SerializeField]
        private Material whiteboxMaterial;
        public E0Session Session { get; private set; }
        public Camera PlanCamera => planCamera;
        public E0DistrictView District { get; private set; }
        public E0DeskHud Hud { get; private set; }
        public E0KeyBindings KeyBindings { get; private set; }
        public string Selected { get; private set; }

        private IPlanSelector _selector;
        private IPlanCamera _cameraRig;
        private InputAction _point, _click, _rotate;
        private Vector2 _pressPoint;
        private bool _dragging, _paused, _pressedOnMap, _pressedCrossing;
        private Canvas _hudCanvas;
        private E0Layout _map;
        private DistrictSaveStore _saveStore;
        private string _lastCheckpoint;
        private string _pressed, _feedback;
        private int _zoomSteps;
        private Vector2Int _screenSize;
        private void Awake()
        {
            var preview = transform.Find("Editor district preview");
            if (preview) preview.gameObject.SetActive(false);
            _map = E0Layout.Read(districtLayout);
            Session = new E0Session(_map, approvalProfile);
            _saveStore = DistrictSaveStore.Open();
            bool resume = DistrictSaveStore.ResumeRequested;
            DistrictSaveStore.ResumeRequested = false;
            if (resume)
            {
                var rewind = E0Layout.Read(Resources.Load<TextAsset>("RewindDistrict"));
                var profile = Resources.Load<ApprovalProfile>("RewindApproval");
                bool loaded = _saveStore.TryRead(data => {
                    if (!E0Session.TryRestore(data, _map, approvalProfile, rewind, profile, out var restored)) return false;
                    Session = restored;
                    _map = restored.Board.Layout;
                    _zoomSteps = Mathf.Clamp(data.zoom, -4, 6);
                    if (restored.CanEdit && (restored.SurfaceVisible && restored.Board.TryFind(data.selected, out _) ||
                        restored.Underground && restored.Round != null && data.selected == RewindPlan.JunctionId)) Selected = data.selected;
                    return true;
                });
                if (!loaded) _feedback = "This notebook could not be read. A fresh survey is open.";
            }
            _selector = selectorObject.GetComponent<IPlanSelector>();
            _selector.UseDistrictRules();
            _cameraRig = planCamera.GetComponent<IPlanCamera>();
            CreateDistrictView();
            Hud = gameObject.AddComponent<E0DeskHud>();
            Hud.Initialize(Submit, Replay, CriteriaVisibilityChanged, cinemaBarsPrefab, regularFont, approvalSidebar, Session.Profile);
            Hud.BindNotebook(buildingHoverPrefab ? buildingHoverPrefab.Catalog : null, () => SaveNotebook(true));
            if (Session.Round != null) Hud.OpenRewindDesk(Session, SignTransfer);
            _hudCanvas = Hud.GetComponentInChildren<Canvas>();
            if (buildingHoverPrefab)
                Instantiate(buildingHoverPrefab, Hud.HoverArea, false).SetMapPicker(planCamera, BuildingUnderPointer, StreetCondition);
            _point = _selector.Pointer;
            _click = _selector.Click;
            _rotate = District.Building(_map.warehouse).Rotation;
            KeyBindings = new E0KeyBindings(_rotate.actionMap);
            KeyBindings.Changed += Refresh;
            _point.Enable();
            _click.Enable();
            _rotate.Enable();
            FitCamera(true, true);
            _cameraRig.SetPlanInputEnabled(!Session.InCinema && Session.Layer != MapLayer.Separated);
            Refresh();
            if (Session.Step == TutorialStep.ReadCriteria) Hud.OpenAssessment();
            if (Session.Step == TutorialStep.EndingReview) Hud.OpenLastStreet();
        }

        private void CreateDistrictView()
        {
            District = gameObject.AddComponent<E0DistrictView>();
            District.Initialize(districtGrid, whiteboxMaterial, Session.Board, buildingPrefab, _selector, gridCursor.GetComponent<IPlanCursor>(), placementAudio, regularFont, surfaceGround, surfaceLandmarks);
            District.BindLayers(planCamera, layerViewPrefab);
        }

        private void FitCamera(bool reset = false, bool initializeSurface = false)
        {
            _screenSize = new Vector2Int(Screen.width, Screen.height);
            if (Session.Layer == MapLayer.Separated && !initializeSurface) return;
            if (Session.InCinema)
            {
                FrameTraffic();
                return;
            }
            planCamera.rect = E0DeskHud.MapViewport;
            planCamera.orthographic = true;
            float tile = districtGrid.cellSize.x;
            float height = _map.depth * tile;
            Vector3 focus = new Vector3(_map.width * tile * .5f, 0, height * .5f);
            _cameraRig.CenterPlan(focus, reset);
            var halfSize = new Vector3(_map.width * tile * .5f, 5f, height * .5f);
            float defaultSize = DistrictFraming.Fit(planCamera, halfSize, tile * .7f);
            planCamera.orthographicSize = defaultSize / Mathf.Pow(1.2f, _zoomSteps);
        }

        private void FrameTraffic()
        {
            if (Session.Step == TutorialStep.EndingPreview)
            {
                planCamera.rect = new Rect(0, 0, 1, 1);
                Bounds shot = District.OutcomeFrame(Session);
                _cameraRig.CenterPlan(shot.center, true);
                planCamera.orthographicSize = DistrictFraming.Fit(planCamera, shot.extents, districtGrid.cellSize.x * 1.6f);
                return;
            }
            var bounds = DistrictFraming.TrafficArea(_map, District.Center);
            planCamera.rect = new Rect(0, 0, 1, 1);
            float unit = districtGrid.cellSize.x;
            float trafficSize = DistrictFraming.Fit(planCamera, bounds.extents, unit * 1.4f);
            var site = District.Center(_map.roadFailure.Cell);
            float closeSize = DistrictFraming.Fit(planCamera, new Vector3(unit,unit*.3f,unit),unit*.45f);
            float focus = Session.Step == TutorialStep.Incident ? 1f :
                Mathf.SmoothStep(0,1,Mathf.InverseLerp(E0Session.TrafficSeconds-1.3f,E0Session.TrafficSeconds,Session.Elapsed));
            var center = Vector3.Lerp(bounds.center,site,focus);
            float size = Mathf.Lerp(trafficSize,closeSize,focus);
            if (Session.Step == TutorialStep.Incident && Session.Underground)
            {
                float widen = Mathf.SmoothStep(0,1,Mathf.InverseLerp(3.9f,E0Session.IncidentSeconds,Session.Elapsed));
                var district = new Vector3(_map.width*unit/2,0,_map.depth*unit/2);
                center = Vector3.Lerp(center,district,widen);
                size = Mathf.Lerp(size,DistrictFraming.Fit(planCamera,district+Vector3.up*5,unit*.7f),widen);
            }
            _cameraRig.CenterPlan(center,true);
            planCamera.orthographicSize = size;
        }

        private void OnDestroy()
        {
            if (KeyBindings == null) return;
            KeyBindings.Changed -= Refresh;
            KeyBindings.Dispose();
        }

        private void Zoom()
        {
            bool closer = KeyBindings.Pressed(E0Command.ZoomIn);
            bool farther = KeyBindings.Pressed(E0Command.ZoomOut);
            if (closer == farther || Session.InCinema) return;
            if (Session.Layer == MapLayer.Separated)
            {
                District.Layers.Zoom(closer ? 1 : -1);
                return;
            }
            int next = Mathf.Clamp(_zoomSteps + (closer ? 1 : -1), -4, 6);
            if (next == _zoomSteps) return;
            _zoomSteps = next;
            FitCamera();
        }

        private void Update()
        {
            if (_selector.Paused != _paused)
            {
                _paused = _selector.Paused;
                CancelDrag();
                _hudCanvas.gameObject.SetActive(!_paused);
            }
            if (_paused)
            {
                gridCursor.SetActive(false);
                return;
            }
            if (_screenSize.x != Screen.width || _screenSize.y != Screen.height)
                FitCamera();
            TutorialStep previous = Session.Step;
            MapLayer previousLayer = Session.Layer;
            Session.Advance(Time.deltaTime);
            if (previous != Session.Step || previousLayer != Session.Layer)
            {
                if (Session.Step == TutorialStep.Review || Session.Step == TutorialStep.EndingReview)
                {
                    _cameraRig.SetPlanInputEnabled(true);
                    FitCamera(true);

                }
                _feedback = null;
                Refresh();
                if (Session.Step == TutorialStep.EndingReview) Hud.OpenLastStreet();
            }

            if (Session.InCinema)
            {
                FrameTraffic();
                Hud.PresentIncidentFilm(Session);
            }
            HandleInput();
            District.Animate(Session);
            if (Session.Round != null)
                District.ShowFreightTraces(Hud.ShowFreightOverlay && Session.Step == TutorialStep.Replanning &&
                    Session.SurfaceVisible && !Session.InspectingDrivers);
            UpdateAnnotations();
        }

        private string BuildingUnderPointer(Vector2 point)
        {
            if (_selector.Paused || _dragging || Session.InspectingDrivers || !Session.SurfaceVisible || Session.InCinema
                || Hud.BlocksMapPointer(point)) return null;
            var plot = District.Pick(planCamera, point);
            return plot?.Id == "playground" ? "School" : plot?.Definition.use;
        }

        private BuildingCondition StreetCondition(Vector2 point)
        {
            if (Session.Step != TutorialStep.EndingReview) return BuildingCondition.AsFound;
            return StreetAftermath.Condition(Session, District.Pick(planCamera, point)?.Id);
        }

        private void HandleInput()
        {
            if (Hud.NotebookOpen)
            {
                gridCursor.SetActive(false);
                return;
            }
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null)
            {
                if (keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed)
                    Zoom();
                else if (MapLayerView.ShiftPressed())
                {
                    bool previousLayerWasInner = Session.Underground;
                    if (Session.ChangeLayer())
                    {
                        CancelDrag();
                        if (!Session.SurfaceVisible || previousLayerWasInner) Selected = null;
                        _feedback = null;
                        _cameraRig.SetPlanInputEnabled(Session.Layer != MapLayer.Separated);
                        Refresh();
                        if (Session.Layer == MapLayer.Outer) FitCamera();
                    }
                }

                if (KeyBindings.Pressed(E0Command.Pause))
                {
                    CancelDrag();
                    return;
                }
            }

            int turn = GridRotation.PressedTurn(_rotate);
            if (turn != 0 && Session.CanEdit && !_dragging) Rotate(Selected, turn);
            Vector2 pos = _point.ReadValue<Vector2>();
            bool onMap = planCamera.pixelRect.Contains(pos) && !Hud.BlocksMapPointer(pos);
            if (Session.Underground)
            {
                gridCursor.SetActive(false);
                if (Session.Step == TutorialStep.Replanning && Session.Underground && onMap && _click.WasReleasedThisFrame() &&
                    District.CellAt(pos, out var cell) && cell == Session.Round.JunctionCell)
                {
                    Selected = RewindPlan.JunctionId;
                    _feedback = "Selected water junction L9. Turn the valve to trace a different route.";
                    Refresh();
                }
                return;
            }
            bool canSelect = Session.CanEdit || Session.Step == TutorialStep.ReadCriteria || Session.Step == TutorialStep.VehicleEntrances;
            bool overUpperGrid = Session.Layer != MapLayer.Separated ||
                District.CellAt(pos, out var surfaceCell) && Session.Board.Extent.Contains(surfaceCell);
            gridCursor.SetActive(onMap && overUpperGrid && canSelect && !Session.InspectingDrivers);
            if (!canSelect) return;
            if (_click.WasPressedThisFrame())
            {
                _pressPoint = pos;
                _pressedOnMap = onMap;
                _pressed = onMap ? District.Pick(planCamera, pos)?.Id : null;
                _pressedCrossing = _pressedOnMap && _pressed == null && OnFreightCrossing(pos);
            }
            if (Session.CanDrag(_pressed) && !_dragging
                && (pos - _pressPoint).sqrMagnitude >= 16f)
            {
                Select(_pressed, false);
                _dragging = District.BeginDrag(_pressed, _pressPoint);
            }
            if (_dragging) District.Drag(pos, Session, onMap);
            if (!_click.WasReleasedThisFrame())
                return;
            string from = _pressed;
            _pressed = null;
            if (_dragging)
            {
                string destination = onMap ? District.GroundPlot(pos)?.Id : null;
                bool placed = false;
                if (onMap)
                {
                    if (Session.Step == TutorialStep.Review && (destination == null || destination == from) &&
                        District.TryDropOrigin(pos, out var origin))
                        placed = Session.MoveReviewPlot(from, origin, out _feedback);
                    else
                        placed = Session.Exchange(from, destination, out _feedback);
                }
                District.EndDrag(placed);
                _dragging = false;
                FinishPlacement(placed);
                return;
            }
            if (_pressedOnMap && from != null && Session.Step == TutorialStep.Replanning &&
                !Session.CanDrag(from) && (pos - _pressPoint).sqrMagnitude >= 16f)
            {
                Select(from, false);
                return;
            }
            if (!onMap || !_pressedOnMap) return;
            if (from == null)
            {
                if ((pos - _pressPoint).sqrMagnitude >= 16f) return;
                if (_pressedCrossing && OnFreightCrossing(pos) && Session.InspectDrivers())
                {
                    Selected = null;
                    _feedback = null;
                    Refresh();
                }
                else if (Session.InspectingDrivers)
                {
                    Session.PutAwayDriverSight();
                    Selected = null;
                    _feedback = null;
                    Refresh();
                }
                return;
            }
            string to = District.Pick(planCamera, pos)?.Id;
            if (to != from && Session.CanExchange(from, to))
                Exchange(from, to);
            else if (from == to && Session.CanExchange(Selected, to))
                Exchange(Selected, to);
            else if (from == to)
                Select(to);
        }

        private bool OnFreightCrossing(Vector2 point) =>
            Session.FirstFreePlan && Session.Step == TutorialStep.Replanning && Session.SurfaceVisible &&
            District.CellAt(point, out var cell) && cell == Session.Round.Sites.crossing.Cell;

        private void Select(string id, bool inspect = true)
        {
            Selected = id;
            if (!inspect || id != _map.market || !Session.InspectDrivers())
                Session.PutAwayDriverSight();
            if (id != null)
            {
                Plot plot = Session.Board.Find(id);
                if (Session.Step == TutorialStep.VehicleEntrances) Session.ViewedEntrances();
                else Session.FinishBriefing();
                string mobility = Session.Step == TutorialStep.Replanning ? Session.Round.PlacementHint(id) :
                    plot.Definition.movable ? "movable" : "fixed";
                _feedback = Session.InspectingDrivers ? null :
                    $"{plot.Definition.label}   /   {plot.Bounds.width} × {plot.Bounds.height}   /   {mobility}";
            }

            Refresh();
        }

        private void CancelDrag()
        {
            District.EndDrag(false);
            _pressedOnMap = _pressedCrossing = false;
            _dragging = false;
            _pressed = null;
        }

        private void Rotate(string id, int direction)
        {
            if (id == null || id == RewindPlan.JunctionId || !Session.SurfaceVisible)
            {
                Session.Rotate(id, direction, out _feedback);
                Refresh();
                return;
            }
            Plot plot = Session.Board.Find(id);
            if (District.RotationOf(id).TryRotate(plot.Origin, direction,
                (bounds, turns) => Session.Rotate(id, direction, out _feedback)))
            {
                District.AnimateTurn(Session.Board.Find(id), direction);
                if (Session.Step == TutorialStep.ExchangeMarket) _feedback = null;
            }

            Refresh();
        }

        private void Exchange(string from, string target) => FinishPlacement(Session.Exchange(from, target, out _feedback));

        private void FinishPlacement(bool placed)
        {
            if (placed)
            {
                District.SyncPoses();
                Selected = null;
            }

            Refresh();
        }

        private void CriteriaVisibilityChanged(bool open)
        {
            var previous = Session.Step;
            if (open) Session.ViewedCriteria();
            else Session.FinishBriefing();
            if (Session.Step != previous) Refresh();
        }

        private void Submit()
        {
            if (_selector.Paused) return;
            if (Session.ReadyToRewind)
            {
                Rewind();
                return;
            }
            if (Session.Submit(out _feedback))
            {
                Selected = null;
                Hud.ResetDrawer();
                _zoomSteps = 0;
                District.Layers.Show(Session.Layer);
                _cameraRig.SetPlanInputEnabled(false);
                FitCamera(true);
                District.Animate(Session);
            }
            Refresh();
        }

        private void Rewind()
        {
            var layout = E0Layout.Read(Resources.Load<TextAsset>("RewindDistrict"));
            var profile = Resources.Load<ApprovalProfile>("RewindApproval");
            if (!Session.BeginRewind(layout, profile)) return;
            CancelDrag();
            District.Retire(surfaceGround, surfaceLandmarks);
            CreateDistrictView();
            _map = layout;
            Selected = null;
            _feedback = null;
            _zoomSteps = 0;
            _cameraRig.SetPlanInputEnabled(true);
            Hud.CloseNotebook();
            Hud.OpenRewindDesk(Session, SignTransfer);
            FitCamera(true);
            Refresh();
        }

        private void SignTransfer()
        {
            if (_selector.Paused || Session.Step != TutorialStep.Replanning) return;
            Session.Round.Sign(out _feedback);
            Refresh();
        }

        private void Replay()
        {
            District.Layers.Show(MapLayer.Outer);
            _cameraRig.SetPlanInputEnabled(true);
            var previous = Session;
            Session = new E0Session(_map, approvalProfile);
            Session.RetainNotebook(previous);
            Hud.CloseNotebook();
            Selected = null;
            _pressed = null;
            _feedback = null;
            _zoomSteps = 0;
            Hud.ResetDrawer();
            District.ResetPresentation(Session.Board);
            FitCamera(true);
            Refresh();
        }

        private void UpdateAnnotations()
        {
            void Tag(int n, string id, string message)
            {
                Vector3 location = Vector3.zero;
                if (id != null)
                {
                    RectInt bounds = Session.Board.Find(id).Bounds;
                    location = (Session.SurfaceVisible ? District.SurfaceCenter(bounds) : District.Center(bounds)) + Vector3.up * 5f;
                    if (id == _map.garage)
                        location += Vector3.forward * (bounds.height * districtGrid.cellSize.z * .55f);
                }

                Hud.Annotation(n, planCamera, location, message);
            }

            if (Session.Round != null)
            {
                string id = Session.Step == TutorialStep.Replanning && Session.SurfaceVisible &&
                    !Session.InspectingDrivers ? Selected : null;
                Tag(0, id, id == null ? null : Session.Round.NameOf(id));
                string other = Session.Round.Partner(id);
                Tag(1, other, other == null ? null : Session.Round.NameOf(other));
                Tag(2, null, null);
            }
            else if (Session.Step == TutorialStep.ExchangeMarket)
            {
                Tag(0, _map.market, "Market");
                Tag(1, _map.exchangePlot, "Exchange plot");
                Tag(2, _map.designatedHome, "Designated residence");
            }
            else
            {
                string id = Session.Step == TutorialStep.RotateWarehouse ? _map.warehouse :
                    Session.Step == TutorialStep.Review ? Selected ?? _map.garage : null;
                string label = id == _map.garage ? "Garage footprint" : id == null ? null : Session.Board.Find(id).Definition.label;
                Tag(0, id, Session.Step == TutorialStep.RotateWarehouse ? "Warehouse" : label);
                Tag(1, null, null);
                Tag(2, null, null);
            }
        }

        private void Refresh()
        {
            District.Refresh(Session, Selected);
            Hud.Refresh(Session, Selected, _feedback, KeyBindings);
            SaveNotebook(false);
        }

        public void SaveNotebook(bool manual)
        {
            if (_saveStore == null || Session == null || !Hud) return;
            var checkpoint = Session.Capture();
            checkpoint.selected = Selected;
            checkpoint.zoom = _zoomSteps;
            string payload = JsonUtility.ToJson(checkpoint);
            if (payload == _lastCheckpoint)
            {
                if (manual) Hud.ShowSaveResult(true);
                return;
            }
            bool saved = _saveStore.Save(checkpoint, out string error);
            if (saved) _lastCheckpoint = payload;
            else _feedback = error;
            if (manual) Hud.ShowSaveResult(saved);
            if (!saved) Hud.Refresh(Session, Selected, _feedback, KeyBindings);
        }

        private void OnApplicationPause(bool paused) { if (paused) SaveNotebook(false); }
        private void OnApplicationQuit()
        {
            SaveNotebook(false);
        }
    }
}

using System.Collections.Generic;
using UnityEngine;
using Mirrorhold.Planning;

namespace Mirrorhold.E0
{
    public sealed partial class E0DistrictView : MonoBehaviour
    {
        public const string GroundCoverName = "Ground below carriageway";
        private const string Stone = "#C4BBA9", Slate = "#747E85", Ink = "#444B50";
        private const string Brass = DistrictSurveyArtwork.EntranceColor, Moss = "#8EAA95", Copper = "#C77960", Pipe = "#7DAABB";
        private DistrictSurveyArtwork _survey;
        private DistrictScenery _scenery;
        private readonly Dictionary<string, Transform> _plots = new Dictionary<string, Transform>();
        private readonly Dictionary<GameObject, string> _pickable = new Dictionary<GameObject, string>();
        private readonly Dictionary<string, GameObject> _foundations = new Dictionary<string, GameObject>();
        private GameObject _buildingPrefab, _preview;
        private IPlanSelector _selector;
        private IPlanCursor _cursor;
        private PlacementRecordings _sounds;
        private string _dragged, _exchangeTarget;
        private Vector3Int _grabCell;
        private DistrictBoard _board;
        private Grid _grid;
        private Transform _surface, _underground, _selection, _target, _trafficA, _trafficB, _settlement;
        private Transform _garageOutline, _streets, _incidentPipe;
        private E0StreetRupture _rupture;
        private readonly List<Transform> _entrances = new List<Transform>();
        private Material _entranceGold;
        private bool _pulsingEntrances;
        private GameObject _groundCover;
        private MeshRenderer _gridBacking;
        private bool _backingWasHidden;
        public MapLayerView Layers { get; private set; }
        private float _unit;
        public Vector3 Center(Vector2Int p) => _grid.GetCellCenterWorld(new Vector3Int(p.x, 0, p.y));
        public Vector3 Center(RectInt area) => (Center(area.min) + Center(area.max - Vector2Int.one)) * .5f;
        private Vector3 SurfaceOffset => Layers ? Layers.SurfaceOffset : Vector3.zero;
        public Vector3 SurfaceCenter(RectInt area) => Center(area) + SurfaceOffset;
        public void Initialize(Grid grid, Material material, DistrictBoard board, GameObject prefab, IPlanSelector selector, IPlanCursor cursor, PlacementRecordings sounds, Font font, Transform surfaceGround, Transform surfaceLandmarks = null)
        {
            _grid = grid;
            _unit = grid.cellSize.x;
            _board = board;
            _survey = new DistrictSurveyArtwork(material, font);
            _buildingPrefab = prefab;
            _selector = selector;
            _cursor = cursor;
            _sounds = sounds;
            _surface = Group("Surface plan", transform);
            surfaceGround.SetParent(_surface, false);
            _groundCover = surfaceGround.Find(GroundCoverName).gameObject;
            if (surfaceLandmarks)
            {
                surfaceLandmarks.SetParent(_surface, false);
                _scenery = new DistrictScenery(surfaceLandmarks, _unit);
            }
            _underground = Group("Underground survey", transform);
            _entranceGold = new Material(Tint(Brass));
            BuildTerrain();
            _survey.Draw(_surface, board.Extent, _unit, false);
            _survey.Draw(_underground, board.Extent, _unit, true);
            var floor = grid.transform.parent ? grid.transform.parent.Find("Plane") : null;
            _gridBacking = floor ? floor.GetComponent<MeshRenderer>() : null;
            _backingWasHidden = _gridBacking && _gridBacking.forceRenderingOff;
            foreach (Plot plot in board.Plots)
                BuildPlot(plot);
            BuildWaterway();
            _selection = Outline("Selected plot", _surface, Brass);
            _target = Outline("Tutorial plot", _surface, "#C5DAA9");
            _settlement = Outline("Settlement", _surface, Copper);
            Frame(_settlement, board.Find(board.Layout.garage).Bounds, 1.2f);
            _garageOutline = Outline("Garage footprint", _underground, Brass);
            Frame(_garageOutline, board.Find(board.Layout.garage).Bounds, .35f);
            _trafficA = Vehicle("Through traffic", "#D9C398");
            _trafficB = Vehicle("Turning traffic", Moss);
            SyncPoses();
        }

        public void BindLayers(Camera camera, MapLayerView prefab)
        {
            Layers = Instantiate(prefab, transform, false);
            Layers.ReadKeyboard = false;
            Layers.Bind(_surface, _underground, camera, E0DeskHud.LayerComparisonArea);
            _cursor.BindSurface(Layers);
        }

        private static Transform Group(string label, Transform parent)
        {
            var t = new GameObject(label).transform;
            t.SetParent(parent, false);
            return t;
        }

        private Material Tint(string hex) => _survey.Tint(hex);

        private Transform Box(string label, Transform parent, Vector3 position, Vector3 size, string color)
            => DistrictSurveyArtwork.Box(label, parent, position, size, Tint(color));

        private Transform Tile(string name, Transform parent, Vector2Int cell, float y, Vector3 size, string color) => Box(name, parent, Center(cell) + Vector3.up * y, size, color);
        private void BuildTerrain()
        {
            var site = Center(_board.Layout.roadFailure.Cell);
            Box("Soil beneath the street", _surface, site + Vector3.down * (_unit*.40f),
                new Vector3(_unit+.1f, _unit*.16f, _unit+.1f), "#413D38");
            // Put the four vertical faces just outside the road tile, beneath the intact terrain.
            foreach (Vector3 normal in new[] { Vector3.left, Vector3.right, Vector3.forward, Vector3.back })
            {
                var size = normal.x == 0 ? new Vector3(_unit, _unit*.38f, .08f) : new Vector3(.08f, _unit*.38f, _unit);
                Box("Cut soil", _surface, site + normal*(_unit*.5f+.04f) + Vector3.down*(_unit*.19f+.04f), size, "#57605D");
            }
            _streets = Group("Streets", _surface);
        }

        private void BuildPlot(Plot p)
        {
            Transform t = Group(p.Definition.label, _surface);
            _plots.Add(p.Id, t);
            float w = p.Definition.width * _unit, d = p.Definition.depth * _unit;
            var foundation = Instantiate(_buildingPrefab, t);
            foundation.name = "Building · " + p.Definition.label;
            DistrictSurveyArtwork.FitFoundation(foundation.transform, p, _unit);
            foundation.GetComponent<IPlanBuilding>().AttachToPlot(t, _sounds);
            _pickable.Add(foundation, p.Id);
            _foundations.Add(p.Id, foundation);
            DistrictArtwork.PlacePlot(p, t, _unit);

            if (p.Definition.hazards != null)
                foreach (var band in p.Definition.hazards)
                    DrawHazard(t, band, w, d);

            var hit = foundation.GetComponent<BoxCollider>();
            hit.center = Vector3.up * 1.7f;
            hit.size = new Vector3(1f, 4.3f, 1f);
            if (p.HasEntrance)
                _entrances.Add(DistrictSurveyArtwork.Entrance(p, t, _unit, _entranceGold));
        }

        private void DrawHazard(Transform plot, SurfaceHazard band, float plotWidth, float plotDepth)
        {
            var origin = new Vector3(band.x * _unit - plotWidth / 2, .86f, band.z * _unit - plotDepth / 2);
            float w = band.width * _unit, d = band.depth * _unit;
            const string red = "#B43F38";
            if (!band.hatched)
            {
                Box("Factory hazard band", plot, origin + new Vector3(w / 2, 0, d / 2), new Vector3(w, .06f, d), red);
                return;
            }

            var mark = Group("Warehouse hazard band", plot);
            mark.localPosition = origin;
            const float stroke = .24f;
            Box("West edge", mark, new Vector3(0, 0, d / 2), new Vector3(stroke, .06f, d), red);
            Box("East edge", mark, new Vector3(w, 0, d / 2), new Vector3(stroke, .06f, d), red);
            Box("South edge", mark, new Vector3(w / 2, 0, 0), new Vector3(w, .06f, stroke), red);
            Box("North edge", mark, new Vector3(w / 2, 0, d), new Vector3(w, .06f, stroke), red);
            // Clip each diagonal to the authored rectangle so the hatching stays inside its edge.
            for (float x = -d + 1f; x < w; x += 1.6f)
            {
                float low = Mathf.Max(0, -x), high = Mathf.Min(d, w - x);
                var start = new Vector3(x + low, 0, low);
                var end = new Vector3(x + high, 0, high);
                var hatch = Box("Hatch", mark, (start + end) / 2, new Vector3(stroke, .04f, (end - start).magnitude), Ink);
                hatch.localRotation = Quaternion.LookRotation(end - start);
            }
        }

        private void BuildWaterway()
        {
            E0Layout map = _board.Layout;
            if (map.oldChannel != null && map.oldChannel.Length > 0)
                DrawUtilityNetwork(map);
            else
                DrawLegacyWaterway();

            // A survey mark remains legible above the occupied storm-drain tile.
            Vector2Int drain = _board.Layout.drain.Cell;
            Tile("Drain inlet", _underground, drain, .8f, new Vector3(3.8f, 1.3f, 3.8f), Stone);
            for (int i = -1; i <= 1; i++)
                Box("Storm drain", _surface, Center(drain) + new Vector3(i * .7f, 3.5f, 0), new Vector3(.4f, .2f, 3), Ink);
        }

        private void DrawUtilityNetwork(E0Layout map)
        {
            DrawPipe("Old waterway", map.oldChannel, "#B85E48", 1.15f, "LegacyPipe");
            DrawPipe("Storm collector", map.collector, "#609AB1", .78f, "CollectorPipe");
            DrawPipe("Inactive bypass", map.bypass, "#68A793", map.rewind == null ? .42f : 1.15f, "BypassPipe");
            foreach (var id in new[] { "factory", "square", "pump", "market-court" })
                if (_board.TryFind(id, out var plot))
                    Frame(Outline(plot.Definition.label + " footprint", _underground, "#88938E"), plot.Bounds, .22f);

            SurveyMark("V", map.oldChannel[0], Copper);
            SurveyMark("J", map.bypass[0], Brass);
            SurveyMark("X", map.damage[0], "#C64F42");
            SurveyMark("D", map.drain, "#48809B");
            SurveyMark("A", map.bypassAccess, "#477F70");
            SurveyMark("P", map.collector[map.collector.Length - 1], Ink);
            Vector3 access = Center(map.bypassAccess.Cell);
            Box("Maintenance cover", _surface, access + Vector3.up * 1.02f, new Vector3(3.5f, .20f, 3.5f), Ink);
            for (int i = -1; i <= 1; i++)
                Box("Cover slot", _surface, access + new Vector3(i * .70f, 1.14f, 0), new Vector3(.28f, .12f, 2.3f), Stone);
        }

        private void DrawLegacyWaterway()
        {
            foreach (Vector2Int c in _board.Waterway)
            {
                bool damaged = _board.IsDamaged(c);
                Tile("Waterway bed", _underground, c, .18f, new Vector3(_unit - .3f, .2f, _unit - .3f), damaged ? "#93604E" : "#566869");
                foreach (Vector2Int n in new[]
                {
                    Vector2Int.up,
                    Vector2Int.right,
                    Vector2Int.down,
                    Vector2Int.left
                }

                )
                {
                    if (!_board.HasWaterway(c + n))
                        continue;
                    float length = damaged ? _unit * .35f : _unit * .5f;
                    Vector3 dir = new Vector3(n.x, 0, n.y);
                    Vector3 pos = Center(c) + dir * (_unit - length) * .5f + Vector3.up;
                    Transform pipe = Box("Buried waterway", _underground, pos, new Vector3(1.8f, 1.8f, length), damaged ? Copper : Pipe);
                    pipe.localRotation = Quaternion.LookRotation(dir);
                }

                if (damaged)
                    Tile("Damaged joint", _underground, c, .65f, new Vector3(2, .9f, 2), "#E4BE9E");
            }
        }

        private void DrawPipe(string name, Site[] route, string tint, float height, string coating)
        {
            var group = Group(name, _underground);
            bool oldMain = route == _board.Layout.oldChannel;
            var segment = DistrictArtwork.PlacePipe(group, route, _unit, height, coating,
                oldMain ? _board.Layout.damage[0].Cell : (Vector2Int?)null,
                oldMain ? _board.Layout.roadFailure.Cell : (Vector2Int?)null,
                _board.Layout.rewind != null && (oldMain || route == _board.Layout.bypass) ? _board.Layout.bypass[0].Cell : (Vector2Int?)null);
            if (oldMain) _incidentPipe = segment;
            for (int i = 1; i < route.Length; i++)
            {
                Vector3 start = Center(route[i - 1].Cell) + Vector3.up * height;
                Vector3 end = Center(route[i].Cell) + Vector3.up * height;
                Vector3 direction = (end - start).normalized;
                if (_board.IsDamaged(route[i - 1].Cell)) start += direction * 1.6f;
                if (_board.IsDamaged(route[i].Cell)) end -= direction * 1.6f;
                var arrow = Group("Flow arrow", group);
                arrow.position = (start + end) * .5f + Vector3.up * 1.85f;
                arrow.rotation = Quaternion.LookRotation(direction);
                Box("Left", arrow, new Vector3(-.65f, 0, 0), new Vector3(.45f, .25f, 2.3f), tint).localRotation = Quaternion.Euler(0, 37, 0);
                Box("Right", arrow, new Vector3(.65f, 0, 0), new Vector3(.45f, .25f, 2.3f), tint).localRotation = Quaternion.Euler(0, -37, 0);
            }
        }

        private void SurveyMark(string symbol, Site site, string tint)
        {
            var point = Center(site.Cell);
            Box("Node " + symbol, _underground, point + Vector3.up * 1.55f, new Vector3(4.6f, .25f, 4.6f), tint);
            MapText(symbol, _underground, point + Vector3.up * 1.75f, .76f);
        }

        private TextMesh MapText(string value, Transform parent, Vector3 position, float size)
            => _survey.Label(value, parent, parent.InverseTransformPoint(position), size);

        private Transform Vehicle(string label, string color, Transform parent = null)
        {
            Transform t = Group(label, parent ? parent : _surface);
            Box("Body", t, new Vector3(0, 1.4f, 0), new Vector3(2.6f, 2.3f, 4.3f), color);
            Box("Cab", t, new Vector3(0, 1.1f, 2.65f), new Vector3(2.4f, 1.65f, 1.4f), Slate);
            return t;
        }

        private Transform Outline(string label, Transform parent, string tint)
        {
            Transform t = Group(label, parent);
            Box("West", t, new Vector3(-.49f, 0, 0), new Vector3(.025f, .3f, 1), tint);
            Box("East", t, new Vector3(.49f, 0, 0), new Vector3(.025f, .3f, 1), tint);
            Box("North", t, new Vector3(0, 0, .49f), new Vector3(1, .3f, .025f), tint);
            Box("South", t, new Vector3(0, 0, -.49f), new Vector3(1, .3f, .025f), tint);
            return t;
        }

        private void Frame(Transform outline, RectInt bounds, float height)
        {
            outline.position = (outline.parent == _surface ? SurfaceCenter(bounds) : Center(bounds)) + Vector3.up * height;
            outline.localScale = new Vector3(bounds.width * _unit, 1, bounds.height * _unit);
        }

        public void AnimateTurn(Plot plot, int direction)
        {
            DistrictArtwork.RefreshRoads(_board, _streets, _unit);
            _plots[plot.Id].position = SurfaceCenter(plot.Bounds);
            Building(plot.Id).AnimateQuarterTurn(direction);
        }

        public void SyncPoses()
        {
            DistrictArtwork.RefreshRoads(_board, _streets, _unit);
            foreach (Plot p in _board.Plots)
            {
                RotationOf(p.Id).Configure(new Vector2Int(p.Definition.width, p.Definition.depth), p.Turns, true);
                _plots[p.Id].position = SurfaceCenter(p.Bounds);
                _plots[p.Id].rotation = Quaternion.Euler(0, 90 * p.Turns, 0);
                Building(p.Id).ResetPose();
            }

            Physics.SyncTransforms();
        }

        public Plot Pick(Camera camera, Vector2 screenPoint)
        {
            if (!camera.pixelRect.Contains(screenPoint))
                return null;
            GameObject hit = _selector.PickAt(screenPoint);
            if (hit && _pickable.TryGetValue(hit, out string picked))
                return _board.Find(picked);
            return GroundPlot(screenPoint);
        }

        public RotatableBuilding RotationOf(string id) => _foundations[id].GetComponent<RotatableBuilding>();
        public IPlanBuilding Building(string id) => _foundations[id].GetComponent<IPlanBuilding>();

        public bool CellAt(Vector2 screen, out Vector2Int result)
        {
            bool hit = _cursor.TryCell(screen, out var cell);
            result = new Vector2Int(cell.x, cell.z);
            return hit;
        }

        public Plot GroundPlot(Vector2 point) => _cursor.TryCell(point, out var cell)
            ? _board.At(new Vector2Int(cell.x, cell.z)) : null;

        public bool BeginDrag(string id, Vector2 at)
        {
            if (!_cursor.TryCell(at, out _grabCell)) return false;
            var bounds = _board.Find(id).Bounds;
            _grabCell.x = Mathf.Clamp(_grabCell.x, bounds.xMin, bounds.xMax - 1);
            _grabCell.z = Mathf.Clamp(_grabCell.z, bounds.yMin, bounds.yMax - 1);
            _dragged = id;
            _selector.Highlight(_foundations[id]);
            Building(id).Lift();
            return true;
        }

        public bool TryDropOrigin(Vector2 point, out Vector2Int origin)
        {
            origin = default;
            if (_dragged == null || !CellAt(point, out var cell)) return false;
            origin = _board.Find(_dragged).Origin + cell - new Vector2Int(_grabCell.x, _grabCell.z);
            return true;
        }

        public void Drag(Vector2 at, E0Session session, bool overMap)
        {
            if (_dragged == null) return;
            string target = null;
            if (overMap && _cursor.TryCell(at, out Vector3Int cell))
            {
                Plot source = _board.Find(_dragged);
                Vector3 pos = SurfaceCenter(source.Bounds) + _grid.CellToWorld(cell) - _grid.CellToWorld(_grabCell);
                var root = _plots[_dragged];
                string hover = _board.At(new Vector2Int(cell.x, cell.z))?.Id;
                if (session.CanExchange(_dragged, hover))
                {
                    target = hover;
                    pos = SurfaceCenter(_board.Find(target).Bounds);
                }
                root.position = new Vector3(pos.x, root.position.y, pos.z);
            }
            if (_exchangeTarget == target) return;
            ClearPreview();
            if (target == null) return;
            _exchangeTarget = target;
            Building(target).ShowExchangeTarget(true);
            _preview = Building(target).MakeExchangePreview(_surface);
            _preview.transform.SetPositionAndRotation(SurfaceCenter(_board.Find(_dragged).Bounds) + Vector3.up * .95f, _plots[target].rotation);
        }

        private void ClearPreview()
        {
            if (_preview) { _preview.SetActive(false); Destroy(_preview); }
            if (_exchangeTarget != null) Building(_exchangeTarget).ShowExchangeTarget(false);
            _exchangeTarget = null;
        }

        public void EndDrag(bool accepted)
        {
            ClearPreview();
            if (_dragged == null) return;
            Building(_dragged).Release(accepted);
            _plots[_dragged].position = SurfaceCenter(_board.Find(_dragged).Bounds);
            _dragged = null;
        }

        public void Refresh(E0Session session, string selected)
        {
            bool surfaceSelection = selected != null && selected != RewindPlan.JunctionId &&
                session.SurfaceVisible && !session.InspectingDrivers;
            _selector.Highlight(surfaceSelection ? _foundations[selected] : null);
            _scenery?.Refresh(_board);
            Layers.Show(session.Layer);
            _groundCover.SetActive(!session.IncidentCell.HasValue);
            // Keep the team's picking plane in place without obscuring the lower diagram.
            if (_gridBacking) _gridBacking.forceRenderingOff = _backingWasHidden || session.IncidentCell.HasValue || session.Layer == MapLayer.Separated;
            bool editing = session.Step <= TutorialStep.Submit || session.CanEdit;
            _selection.gameObject.SetActive(editing && surfaceSelection);
            if (_selection.gameObject.activeSelf)
                Frame(_selection, _board.Find(selected).Bounds, .92f);
            string target = session.Step == TutorialStep.RotateWarehouse ? _board.Layout.warehouse : session.Step == TutorialStep.ExchangeMarket ? (selected == _board.Layout.market ? _board.Layout.exchangePlot : _board.Layout.market) : null;
            if (session.Step == TutorialStep.Replanning && surfaceSelection) target = session.Round.Partner(selected);
            _target.gameObject.SetActive(target != null && target != selected);
            if (_target.gameObject.activeSelf)
                Frame(_target, _board.Find(target).Bounds, .85f);
            bool traffic = session.Step == TutorialStep.TrafficPreview ||
                (session.Step == TutorialStep.EndingPreview || session.Step == TutorialStep.EndingReview) &&
                (session.Submitted.Ending == RewindEnding.E1Collision || session.Submitted.Ending == RewindEnding.E4Safe);
            _trafficA.gameObject.SetActive(traffic);
            _trafficB.gameObject.SetActive(traffic);
            if (session.Round != null) RefreshRound(session, selected);
            bool showSite = session.Step == TutorialStep.Review && session.IncidentCell.HasValue && session.Layer != MapLayer.Inner;
            _settlement.gameObject.SetActive(showSite);
            if (showSite)
                Frame(_settlement, new RectInt(_board.Layout.roadFailure.Cell, Vector2Int.one), .38f);
        }

        private void Drive(Transform vehicle, Site[] route, float fraction)
        {
            var segment = Mathf.Clamp01(fraction) * (route.Length - 1);
            int i = Mathf.Min(Mathf.FloorToInt(segment), route.Length - 2);
            Vector3 a = Center(route[i].Cell), b = Center(route[i + 1].Cell);
            vehicle.position = Vector3.Lerp(a, b, segment - i) + Vector3.up * .3f;
            vehicle.rotation = Quaternion.LookRotation(b - a);
        }

        public void Animate(E0Session session)
        {
            if (session.Step == TutorialStep.EndingPreview) AnimateOutcome(session);
            if (session.Step == TutorialStep.TrafficPreview)
            {
                float t = session.Elapsed / E0Session.TrafficSeconds;
                Drive(_trafficA, _board.Layout.throughRoute, t / .48f);
                Drive(_trafficB, _board.Layout.turningRoute, (t - .49f) / .51f);
            }

            bool guide = session.Step == TutorialStep.VehicleEntrances;
            if (guide || _pulsingEntrances)
            {
                float pulse = guide ? .5f + .5f*Mathf.Cos(Time.time * Mathf.PI * 2f) : 0f;
                _entranceGold.color = Color.Lerp(Tint(Brass).color, new Color(1f,1f,.40f), pulse);
                foreach (var gate in _entrances) gate.localScale = Vector3.one * (1f + pulse * .65f);
                _pulsingEntrances = guide;
            }

            if (session.IncidentCell.HasValue)
            {
                if (_rupture == null)
                {
                    var c = _board.Layout.roadFailure.Cell;
                    string street = ((char)('A'+c.x)).ToString() + (_board.Extent.height-c.y);
                    _rupture = new E0StreetRupture(_streets.Find(street).GetChild(0),_incidentPipe,_unit,Tint("#8CC6CD"));
                }
                float t = session.Step == TutorialStep.Incident ? session.Elapsed : E0Session.IncidentSeconds;
                float Progress(float start, float end) => Mathf.SmoothStep(0,1,Mathf.InverseLerp(start,end,t));
                _rupture.Animate(Progress(.10f,.85f),Progress(.55f,1.75f),Progress(.05f,.65f)*.48f + Progress(2.45f,3.5f)*.52f);
            }
        }

        // The rewind uses the same grid, ground model and scenery, with a new municipal layout.
        public void Retire(Transform ground, Transform scenery)
        {
            Layers.Show(MapLayer.Outer);
            ground.SetParent(transform, false);
            if (scenery) scenery.SetParent(transform, false);
            if (_gridBacking) _gridBacking.forceRenderingOff = _backingWasHidden;
            _rupture?.Release();
            _rupture = null;
            foreach (Transform root in new[] { _surface, _underground, Layers.transform })
            {
                root.gameObject.SetActive(false);
                root.SetParent(null, false);
                Destroy(root.gameObject);
            }
            Destroy(this);
        }

        public void ResetPresentation(DistrictBoard board)
        {
            _rupture?.Release();
            _rupture = null;
            _board = board;
            SyncPoses();
        }

        private void OnDestroy()
        {
            if (reliefMesh) Destroy(reliefMesh);
            _rupture?.ReleaseMesh();
            if (_entranceGold) Destroy(_entranceGold);
            _survey?.Dispose();
        }
    }
}

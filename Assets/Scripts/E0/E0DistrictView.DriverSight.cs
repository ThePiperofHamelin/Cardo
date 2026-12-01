using UnityEngine;
using UnityEngine.Rendering;

namespace Mirrorhold.E0
{
    public sealed partial class E0DistrictView
    {
        private Transform _awningCorner, _awningOutline, _driverPreview, _clearSight;
        private Transform _warehouseGhost, _factoryGhost, _warehouseEye, _factoryEye;
        private Transform[] _warehouseDashes, _factoryDashes;
        private Bounds _awningBounds;
        private int _driverRouteRevision = -1;
        private bool _hasSightGeometry;
        private Vector3 _lastWarehouseEye, _lastFactoryEye;

        private void BuildMarketAwning(RewindPlan round)
        {
            var market = round.Board.Find(round.Map.market);
            Transform plot = _plots[market.Id];
            var hall = plot.Find(DistrictArtwork.ModelFor(market));
            // Keep the artist's market hall behind the open stalls on the survey parcel.
            hall.localScale *= .57f;
            hall.localPosition = hall.localPosition * .57f + new Vector3(.37f, 0, .46f) * _unit;

            var cell = round.Sites.marketAwning.Cell;
            _awningCorner = Group("Market sightline awning", plot);
            _awningCorner.localPosition = new Vector3(cell.x + .5f - market.Definition.width * .5f, 0,
                cell.y + .5f - market.Definition.depth * .5f) * _unit;
            const string canvas = "#A96C53", linen = "#E2C99B", timber = "#6C6253";
            Transform Part(string name, Transform parent, Vector3 where, Vector3 size, string tint) =>
                Box(name, parent, where * _unit, size * _unit, tint);

            // The rolled-down canvas crosses cab eye height. The nearby counters have open tops.
            _awningBounds = new Bounds(new Vector3(0, .37f, 0) * _unit, new Vector3(.84f, .50f, .68f) * _unit);
            Part("High canvas roof", _awningCorner, new Vector3(0, .59f, 0), new Vector3(.84f, .06f, .68f), canvas);
            foreach (float x in new[] { -.35f, .35f })
            {
                foreach (float z in new[] { -.28f, .28f })
                    Part("Canopy post", _awningCorner, new Vector3(x, .305f, z), new Vector3(.045f, .58f, .045f), timber);
            }
            Part("West hanging canvas", _awningCorner, new Vector3(-.40f, .36f, 0), new Vector3(.04f, .48f, .68f), canvas);
            Part("South hanging canvas", _awningCorner, new Vector3(0, .36f, -.32f), new Vector3(.84f, .48f, .04f), canvas);
            for (int i = -1; i <= 1; i++)
                Part("Woven stripe", _awningCorner, new Vector3(i * .27f, .625f, 0), new Vector3(.095f, .013f, .68f), linen);

            for (int i = 1; i <= 2; i++)
            {
                var stall = Group("Open market stall", plot);
                stall.localPosition = _awningCorner.localPosition + Vector3.right * (_unit * i);
                Part("Counter", stall, new Vector3(0, .058f, 0), new Vector3(.65f, .10f, .38f), timber);
                Part("Open counter top", stall, new Vector3(0, .12f, 0), new Vector3(.73f, .024f, .46f), linen);
                Part("Produce crate", stall, new Vector3(-.15f, .148f, .035f), new Vector3(.19f, .032f, .23f), "#80917B");
                Part("Produce crate", stall, new Vector3(.15f, .148f, -.035f), new Vector3(.19f, .032f, .23f), "#B78A61");
            }

            _awningOutline = Outline("Obstructing canopy edge", _awningCorner, "#F6D894");
            _awningOutline.localPosition = Vector3.up * (.644f * _unit);
            _awningOutline.localScale = new Vector3(.88f * _unit, .075f * _unit, .72f * _unit);
            _awningOutline.gameObject.SetActive(false);
        }

        private void ShowDriverSight(RewindPlan round, bool show)
        {
            if (!show)
            {
                _hasSightGeometry = false;
                if (_driverPreview) _driverPreview.gameObject.SetActive(false);
                _awningOutline.gameObject.SetActive(false);
                return;
            }
            if (!_driverPreview)
            {
                _driverPreview = Group("F7 driver sight survey", _surface);
                var projection = Resources.Load<Material>("DistrictArt/DriverProjection");
                _warehouseGhost = MakeDriver("Warehouse truck preview", "#E9BE77", projection, out _warehouseEye);
                _factoryGhost = MakeDriver("Factory truck preview", "#8CC5C8", projection, out _factoryEye);
                _warehouseDashes = MakeSightDashes("Warehouse sight dashes");
                _factoryDashes = MakeSightDashes("Factory sight dashes");
                _clearSight = Box("Continuous driver sight", _driverPreview, Vector3.zero, Vector3.one, "#B8E8D2");
            }
            _driverPreview.gameObject.SetActive(true);
            if (_driverRouteRevision != round.FreightRevision)
            {
                ParkBeforeJunction(_warehouseGhost, _warehouseEye, round.WarehouseRoute);
                ParkBeforeJunction(_factoryGhost, _factoryEye, round.FactoryRoute);
                _driverRouteRevision = round.FreightRevision;
            }
            DrawDriverSight();
        }

        private Transform MakeDriver(string label, string tint, Material projection, out Transform eye)
        {
            var truck = Vehicle(label, tint, _driverPreview);
            truck.localScale = Vector3.one * (_unit * .116f);
            var cab = truck.Find("Cab");
            var glass = Box("Windscreen", cab, new Vector3(0, .22f, .505f), new Vector3(.80f, .37f, .025f), Slate);
            foreach (float side in new[] { -1.29f, 1.29f })
                foreach (float axle in new[] { -1.36f, 1.85f })
                    Box("Tyre", truck, new Vector3(side, .54f, axle), new Vector3(.43f, 1.04f, 1.10f), Slate);
            eye = Group("Driver eye", cab);
            eye.localPosition = new Vector3(0, .32f, .53f);
            ColorUtility.TryParseHtmlString(tint, out var truckColor);
            var properties = new MaterialPropertyBlock();
            foreach (var part in truck.GetComponentsInChildren<MeshRenderer>())
            {
                part.sharedMaterial = projection;
                Color color = truckColor;
                color.a = part.transform == cab ? .70f : .47f;
                if (part.transform == glass) color = new Color(.82f, .91f, .90f, .80f);
                else if (part.name == "Tyre") color = new Color(.24f, .30f, .31f, .57f);
                properties.SetColor("_BaseColor", color);
                part.SetPropertyBlock(properties);
                part.shadowCastingMode = ShadowCastingMode.Off;
                part.receiveShadows = false;
            }
            return truck;
        }

        private void ParkBeforeJunction(Transform truck, Transform eye, Vector2Int[] route)
        {
            int i = Mathf.Max(0, route.Length - 3);
            var driverCell = Center(route[i]);
            truck.rotation = Quaternion.LookRotation(Center(route[i + 1]) - driverCell);
            truck.position = driverCell + SurfaceOffset + Vector3.up * (_unit * .035f);
            truck.position -= Vector3.ProjectOnPlane(eye.position - truck.position, Vector3.up);
        }

        private Transform[] MakeSightDashes(string label)
        {
            var parent = Group(label, _driverPreview);
            var dashes = new Transform[14];
            for (int i = 0; i < dashes.Length; i++)
                dashes[i] = Box("Sight dash", parent, Vector3.zero, Vector3.one, "#F8D58F");
            return dashes;
        }

        private void LateUpdate()
        {
            // The market mesh can still be turning after the logical quarter-turn has been accepted.
            if (_driverPreview && _driverPreview.gameObject.activeInHierarchy) DrawDriverSight();
        }

        private void DrawDriverSight()
        {
            Vector3 a = _warehouseEye.position, b = _factoryEye.position;
            Vector3 from = _awningCorner.InverseTransformPoint(a), to = _awningCorner.InverseTransformPoint(b);
            if (_hasSightGeometry && from == _lastWarehouseEye && to == _lastFactoryEye) return;
            _hasSightGeometry = true;
            _lastWarehouseEye = from;
            _lastFactoryEye = to;
            var delta = to - from;
            float enter = 0f, leave = 1f;
            // Clip the finite eye-to-eye segment in the moving awning's local coordinates.
            bool blocked = ClipAxis(from.x, delta.x, _awningBounds.min.x, _awningBounds.max.x, ref enter, ref leave)
                && ClipAxis(from.z, delta.z, _awningBounds.min.z, _awningBounds.max.z, ref enter, ref leave)
                && ClipAxis(from.y, delta.y, _awningBounds.min.y, _awningBounds.max.y, ref enter, ref leave)
                && leave - enter > .0001f;
            _awningOutline.gameObject.SetActive(blocked);
            _clearSight.gameObject.SetActive(!blocked);
            _warehouseDashes[0].parent.gameObject.SetActive(blocked);
            _factoryDashes[0].parent.gameObject.SetActive(blocked);
            if (blocked)
            {
                DashedSight(_warehouseDashes, a, Vector3.Lerp(a, b, enter));
                DashedSight(_factoryDashes, b, Vector3.Lerp(a, b, leave));
            }
            else SetSightBar(_clearSight, a, b);
        }

        private static bool ClipAxis(float origin, float direction, float min, float max, ref float enter, ref float leave)
        {
            if (Mathf.Abs(direction) < .00001f) return origin >= min && origin <= max;
            float a = (min - origin) / direction, b = (max - origin) / direction;
            enter = Mathf.Max(enter, Mathf.Min(a, b));
            leave = Mathf.Min(leave, Mathf.Max(a, b));
            return enter <= leave;
        }

        private void DashedSight(Transform[] dashes, Vector3 from, Vector3 to)
        {
            float length = Vector3.Distance(from, to);
            int count = Mathf.Min(dashes.Length, Mathf.CeilToInt(length / (_unit * .24f)));
            float dash = count > 0 ? 1f / (count + (count - 1) * .58f) : 0;
            for (int i = 0; i < dashes.Length; i++)
            {
                dashes[i].gameObject.SetActive(i < count);
                if (i >= count) continue;
                float start = i * dash * 1.58f;
                SetSightBar(dashes[i], Vector3.Lerp(from, to, start), Vector3.Lerp(from, to, start + dash));
            }
        }

        private void SetSightBar(Transform bar, Vector3 from, Vector3 to)
        {
            var direction = to - from;
            bar.position = (from + to) * .5f;
            if (direction.sqrMagnitude > .000001f) bar.rotation = Quaternion.LookRotation(direction);
            bar.localScale = new Vector3(_unit * .052f, _unit * .023f, direction.magnitude);
        }
    }
}

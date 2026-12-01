using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Mirrorhold.Planning
{
    public enum MapLayer { Outer, Inner, Separated }

    [DisallowMultipleComponent]
    public sealed class MapLayerView : MonoBehaviour
    {
        [SerializeField] private Transform outerRoot, innerRoot;
        [SerializeField] private Camera mapCamera;
        [SerializeField] private Text instruction;
        [SerializeField, Min(0f)] private float separationSeconds = .42f;
        [Tooltip("Surface lift as a fraction of the district depth along the inspection camera's heading.")]
        [SerializeField, Range(.05f, .8f)] private float liftFraction = .50f;
        [SerializeField, Range(10f, 45f)] private float inspectionPitch = 35f;
        [SerializeField] private Material cornerGuideMaterial;
        [Tooltip("Space available for the full stack inside the map camera viewport.")]
        [SerializeField] private Rect comparisonArea = new Rect(.03f, .03f, .94f, .94f);

        private const float InspectionFov = 30f;
        public MapLayer Mode { get; private set; }
        public bool ReadKeyboard { get; set; } = true;
        private bool bound, wasOrtho;
        private float elapsed, originalSize, originalFov, originalFar, lift;
        private Vector3 outerStart, originalPosition;
        private Quaternion originalRotation, inspectionRotation;
        private Bounds outerBounds, innerBounds, outerDeck, innerDeck;
        private readonly LineRenderer[] guides = new LineRenderer[4];
        private int zoomSteps;

        public static bool ShowsSurface(MapLayer mode) => mode == MapLayer.Outer || mode == MapLayer.Separated;

        // Difference between the displayed surface and the authored grid in world space, even during the lift.
        public Vector3 SurfaceOffset => Mode == MapLayer.Separated && outerRoot
            ? outerRoot.position - (outerRoot.parent ? outerRoot.parent.TransformPoint(outerStart) : outerStart)
            : Vector3.zero;

        public bool TrySurfacePoint(Vector2 screen, Vector3 gridOrigin, Vector3 normal, out Vector3 gridPoint)
        {
            gridPoint = default;
            if (!bound || !ShowsSurface(Mode) || !mapCamera.pixelRect.Contains(screen)) return false;
            Vector3 offset = SurfaceOffset;
            var ray = mapCamera.ScreenPointToRay(screen);
            var surface = new Plane(normal, gridOrigin + offset);
            if (!surface.Raycast(ray, out float distance) || distance > mapCamera.farClipPlane) return false;
            gridPoint = ray.GetPoint(distance) - offset;
            return true;
        }

        public static MapLayer Next(MapLayer mode) => mode == MapLayer.Outer ? MapLayer.Inner :
            mode == MapLayer.Inner ? MapLayer.Separated : MapLayer.Outer;

        public static string NextHint(MapLayer mode)
        {
            switch (mode)
            {
                case MapLayer.Outer: return "Press Shift to inspect the inner layer.";
                case MapLayer.Inner: return "Press Shift again to lift the surface and see what lies underneath.";
                default: return "Press Shift once more to return to the outer layer.";
            }
        }

        public static bool ShiftPressed()
        {
            var keys = Keyboard.current;
            return keys != null && !keys.leftCtrlKey.isPressed && !keys.rightCtrlKey.isPressed &&
                (keys.leftShiftKey.wasPressedThisFrame || keys.rightShiftKey.wasPressedThisFrame);
        }

        private void Start()
        {
            if (!bound && outerRoot && innerRoot && mapCamera)
                Bind(outerRoot, innerRoot, mapCamera, comparisonArea);
        }

        public void Bind(Transform outer, Transform inner, Camera camera, Rect area)
        {
            if (bound) Show(MapLayer.Outer);
            outerRoot = outer;
            innerRoot = inner;
            mapCamera = camera;
            comparisonArea = area;
            bound = true;
            Show(MapLayer.Outer);
        }

        public void Cycle() => Show(Next(Mode));

        public void Show(MapLayer next)
        {
            if (!bound) return;
            if (Mode == MapLayer.Separated && next != Mode) RestoreSingleView();
            outerRoot.gameObject.SetActive(next != MapLayer.Inner);
            innerRoot.gameObject.SetActive(next != MapLayer.Outer);
            if (next == MapLayer.Separated && Mode != next) BeginInspection();
            Mode = next;
            if (instruction)
            {
                instruction.raycastTarget = false;
                instruction.text = NextHint(Mode);
            }
        }

        private static Bounds GeometryBounds(Transform root, out Bounds deck)
        {
            var bounds = new Bounds(root.position, Vector3.zero);
            deck = bounds;
            float largestFootprint = -1f;
            bool measured = false;
            foreach (var renderer in root.GetComponentsInChildren<Renderer>())
            {
                if (!renderer.enabled || renderer.forceRenderingOff) continue;
                var geometry = renderer.bounds;
                float footprint = geometry.size.x * geometry.size.z;
                if (footprint > largestFootprint)
                {
                    deck = geometry;
                    largestFootprint = footprint;
                }
                if (measured) bounds.Encapsulate(geometry);
                else { bounds = geometry; measured = true; }
            }
            return bounds;
        }

        private void BeginInspection()
        {
            var view = mapCamera.transform;
            originalPosition = view.position;
            originalRotation = view.rotation;
            originalFov = mapCamera.fieldOfView;
            originalSize = mapCamera.orthographicSize;
            originalFar = mapCamera.farClipPlane;
            wasOrtho = mapCamera.orthographic;
            outerStart = outerRoot.localPosition;
            outerBounds = GeometryBounds(outerRoot, out outerDeck);
            innerBounds = GeometryBounds(innerRoot, out innerDeck);
            float heading = outerRoot.eulerAngles.y;
            inspectionRotation = Quaternion.Euler(inspectionPitch, heading, 0f);
            Vector3 horizontal = Quaternion.Euler(0f, heading, 0f) * Vector3.forward;
            lift = Mathf.Max(.01f, liftFraction * (Mathf.Abs(horizontal.x) * outerBounds.size.x
                + Mathf.Abs(horizontal.z) * outerBounds.size.z));
            elapsed = 0f;
            zoomSteps = 0;
            if (cornerGuideMaterial && !guides[0])
            {
                for (int i = 0; i < guides.Length; i++)
                {
                    var line = new GameObject("Layer alignment guide").AddComponent<LineRenderer>();
                    line.transform.SetParent(transform, false);
                    line.sharedMaterial = cornerGuideMaterial;
                    line.startColor = line.endColor = new Color(.78f, .80f, .73f, .57f);
                    line.positionCount = 2;
                    line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    line.receiveShadows = false;
                    guides[i] = line;
                }
            }
        }

        private void RestoreSingleView()
        {
            outerRoot.localPosition = outerStart;
            Physics.SyncTransforms();
            mapCamera.transform.SetPositionAndRotation(originalPosition, originalRotation);
            mapCamera.orthographic = wasOrtho;
            mapCamera.fieldOfView = originalFov;
            mapCamera.orthographicSize = originalSize;
            mapCamera.farClipPlane = originalFar;
            foreach (var guide in guides) if (guide) guide.enabled = false;
        }

        public void Zoom(int direction)
        {
            if (Mode == MapLayer.Separated)
                zoomSteps = Mathf.Clamp(zoomSteps + direction, 0, 4);
        }

        private void Update()
        {
            if (!bound || !ReadKeyboard || Time.timeScale <= 0f) return;
            if (ShiftPressed()) Cycle();
            var keys = Keyboard.current;
            if (Mode != MapLayer.Separated || keys == null || !(keys.leftCtrlKey.isPressed || keys.rightCtrlKey.isPressed)) return;
            bool closer = keys.equalsKey.wasPressedThisFrame || keys.numpadPlusKey.wasPressedThisFrame;
            bool farther = keys.minusKey.wasPressedThisFrame || keys.numpadMinusKey.wasPressedThisFrame;
            Zoom((closer ? 1 : 0) - (farther ? 1 : 0));
        }

        // Fit both boxes to the actual perspective frustum, including the space reserved for the HUD.
        // For each extreme corner, the four inequalities give the allowed camera X/Y at a given distance.
        private Vector3 FitStack(Vector3 pivot, float aspect)
        {
            float tangent = Mathf.Tan(.5f * InspectionFov * Mathf.Deg2Rad);
            Vector2 slopesMin = Vector2.Scale(2f * comparisonArea.min - Vector2.one, new Vector2(aspect, 1f)) * tangent;
            Vector2 slopesMax = Vector2.Scale(2f * comparisonArea.max - Vector2.one, new Vector2(aspect, 1f)) * tangent;
            Vector2 lower = Vector2.negativeInfinity, upper = Vector2.positiveInfinity;
            float nearLimit = mapCamera.nearClipPlane;
            Quaternion inverse = Quaternion.Inverse(inspectionRotation);
            void Include(Bounds bounds)
            {
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = new Vector3((i & 1) == 0 ? bounds.min.x : bounds.max.x,
                        (i & 2) == 0 ? bounds.min.y : bounds.max.y, (i & 4) == 0 ? bounds.min.z : bounds.max.z);
                    Vector3 local = inverse * (corner - pivot);
                    Vector2 xy = new Vector2(local.x, local.y);
                    lower = Vector2.Max(lower, xy - slopesMax * local.z);
                    upper = Vector2.Min(upper, xy - slopesMin * local.z);
                    nearLimit = Mathf.Max(nearLimit, mapCamera.nearClipPlane * 2f - local.z);
                }
            }
            Include(innerBounds);
            var raised = outerBounds;
            raised.center += Vector3.up * lift;
            Include(raised);
            Vector2 span = slopesMax - slopesMin;
            float distance = Mathf.Max(nearLimit, Mathf.Max((lower.x - upper.x) / Mathf.Max(.001f, span.x),
                (lower.y - upper.y) / Mathf.Max(.001f, span.y)));
            Vector2 offset = .5f * (lower + upper - (slopesMax + slopesMin) * distance);
            return pivot + inspectionRotation * new Vector3(offset.x, offset.y, -distance);
        }

        private void LateUpdate()
        {
            if (!bound || Mode != MapLayer.Separated) return;
            elapsed += Time.deltaTime;
            float amount = separationSeconds <= 0f ? 1f : Mathf.SmoothStep(0f, 1f, elapsed / separationSeconds);
            Vector3 rise = Vector3.up * (lift * amount);
            Vector3 nextPosition = outerStart + (outerRoot.parent ? outerRoot.parent.InverseTransformVector(rise) : rise);
            if (outerRoot.localPosition != nextPosition)
            {
                outerRoot.localPosition = nextPosition;
                Physics.SyncTransforms();
            }
            DrawGuides(rise.y);

            float aspect = mapCamera.pixelRect.width / Mathf.Max(1f, mapCamera.pixelRect.height);
            Vector3 pivot = (innerBounds.center + outerBounds.center + Vector3.up * lift) * .5f;
            Vector3 end = FitStack(pivot, aspect);
            Vector3 endForward = inspectionRotation * Vector3.forward;
            float endDepth = Vector3.Dot(pivot - end, endForward);
            Vector3 startForward = originalRotation * Vector3.forward;
            float startDepth = Mathf.Max(mapCamera.nearClipPlane, Vector3.Dot(pivot - originalPosition, startForward));
            float startFov = wasOrtho ? 8f : originalFov;
            float startSpan = wasOrtho ? originalSize : startDepth * Mathf.Tan(.5f * startFov * Mathf.Deg2Rad);
            float endTangent = Mathf.Tan(.5f * InspectionFov * Mathf.Deg2Rad);
            float fov = Mathf.Lerp(startFov, InspectionFov, amount);
            float tangent = Mathf.Tan(.5f * fov * Mathf.Deg2Rad);
            float depth = Mathf.Lerp(startSpan, endDepth * endTangent, amount) / tangent;
            Vector3 aim = Vector3.Lerp(originalPosition + startForward * startDepth, end + endForward * endDepth, amount);
            Quaternion rotation = Quaternion.Slerp(originalRotation, inspectionRotation, amount);
            mapCamera.orthographic = false;
            mapCamera.fieldOfView = 2f * Mathf.Atan(tangent / Mathf.Pow(1.2f, zoomSteps)) * Mathf.Rad2Deg;
            mapCamera.farClipPlane = Mathf.Max(originalFar, depth + outerBounds.size.magnitude + innerBounds.size.magnitude + lift);
            mapCamera.transform.SetPositionAndRotation(aim - rotation * Vector3.forward * depth, rotation);
        }

        private void DrawGuides(float rise)
        {
            if (!guides[0]) return;
            // The plate edges end before the coordinate labels and projecting rooftops.
            Vector3 min = Vector3.Max(outerDeck.min, innerDeck.min);
            Vector3 max = Vector3.Min(outerDeck.max, innerDeck.max);
            for (int i = 0; i < guides.Length; i++)
            {
                Vector3 foot = new Vector3((i & 1) == 0 ? min.x : max.x, innerDeck.max.y, (i & 2) == 0 ? min.z : max.z);
                Vector3 top = new Vector3(foot.x, outerDeck.min.y + rise, foot.z);
                var line = guides[i];
                line.enabled = top.y > foot.y && min.x <= max.x && min.z <= max.z;
                line.startWidth = line.endWidth = Mathf.Max(.005f, lift * .009f);
                line.SetPosition(0, foot);
                line.SetPosition(1, top);
            }
        }

        private void OnDisable()
        {
            if (bound && Mode == MapLayer.Separated && outerRoot && innerRoot && mapCamera)
                Show(MapLayer.Outer);
        }
    }
}

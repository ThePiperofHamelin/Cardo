using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;
using Mirrorhold.Planning;

namespace Grid_System
{
    public class FollowMouseOnGrid : MonoBehaviour, Mirrorhold.E0.IPlanCursor
    {
        [SerializeField] private Camera sceneCamera;
        [SerializeField] private LayerMask layerMask;
        [FormerlySerializedAs("cellIndicator")] [SerializeField] public GameObject mouseFollower;
        [SerializeField] public Grid grid;
        [SerializeField] public InputActionReference mouseAction;

        private Vector3 _lastPosition;
        private MapLayerView _layers;
        private float _cursorBaseHeight;
        private bool _hasCursorBase;

        public void BindSurface(MapLayerView layers)
        {
            if (!_hasCursorBase)
            {
                _cursorBaseHeight = mouseFollower.transform.position.y;
                _hasCursorBase = true;
            }
            _layers = layers;
        }

        public Vector3 GetMousePosition()
        {
            TryCell(mouseAction.action.ReadValue<Vector2>(), out _);
            return _lastPosition;
        }

        public bool TryCell(Vector2 point, out Vector3Int cell)
        {
            cell = default;
            if (!sceneCamera.pixelRect.Contains(point)) return false;
            if (_layers && _layers.Mode == MapLayer.Separated)
            {
                if (!_layers.TrySurfacePoint(point, grid.transform.position, grid.transform.up, out var pointOnGrid)) return false;
                _lastPosition = pointOnGrid + _layers.SurfaceOffset;
                cell = grid.WorldToCell(pointOnGrid);
                return true;
            }
            if (!Physics.Raycast(sceneCamera.ScreenPointToRay(point), out var hit, sceneCamera.farClipPlane, layerMask))
                return false;
            _lastPosition = hit.point;
            cell = grid.WorldToCell(hit.point);
            return true;
        }

        public void FollowMouse() => MoveFollower(Vector3.zero);

        public void FollowBuilding(Vector3 pickupPosition)
        {
            // Even-width buildings can start between cell centres on either axis.
            Vector3 center = grid.GetCellCenterWorld(grid.WorldToCell(pickupPosition));
            Vector3 delta = grid.transform.InverseTransformVector(pickupPosition - center);
            Vector3 pitch = grid.cellSize + grid.cellGap;
            var offset = new Vector3(HalfCellOffset(delta.x, pitch.x), 0f, HalfCellOffset(delta.z, pitch.z));
            MoveFollower(grid.transform.TransformVector(offset));
        }

        private static float HalfCellOffset(float delta, float pitch)
        {
            return Mathf.Abs(delta) > pitch * .25f ? pitch * .5f : 0f;
        }

        private void MoveFollower(Vector3 offset)
        {
            if (!TryCell(mouseAction.action.ReadValue<Vector2>(), out var cell)) return;
            Vector3 position = grid.GetCellCenterWorld(cell) + offset;
            position.y = _layers ? _cursorBaseHeight : mouseFollower.transform.position.y;
            if (_layers) position += _layers.SurfaceOffset;
            mouseFollower.transform.position = position;
        }
    }
}

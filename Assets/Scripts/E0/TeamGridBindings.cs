using UnityEngine;
using UnityEngine.InputSystem;

namespace Mirrorhold.E0
{
    // Implemented by the existing MainGame components. The simulation has no prefab dependencies.
    public interface IPlanSelector
    {
        InputAction Pointer { get; }
        InputAction Click { get; }
        bool Paused { get; }
        void UseDistrictRules();
        GameObject PickAt(Vector2 screenPoint);
        void Highlight(GameObject building);
    }

    public interface IPlanCursor
    {
        bool TryCell(Vector2 point, out Vector3Int cell);
        void BindSurface(Mirrorhold.Planning.MapLayerView layers);
    }

    public interface IPlanCamera
    {
        void CenterPlan(Vector3 focus, bool reset);
        void SetPlanInputEnabled(bool active);
    }

    [System.Serializable]
    public struct PlacementRecordings
    {
        public AudioClip rotation, pickup, drop;
    }

    public interface IPlanBuilding
    {
        InputAction Rotation { get; }
        void AttachToPlot(Transform plot, PlacementRecordings recordings);
        void AnimateQuarterTurn(int direction);
        void ResetPose();
        void Lift();
        void Release(bool accepted);
        void ShowExchangeTarget(bool active);
        GameObject MakeExchangePreview(Transform parent);
    }
}

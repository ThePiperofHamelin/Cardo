using System;
using UnityEngine;

namespace Mirrorhold.Planning
{
    [DisallowMultipleComponent]
    public sealed class RotatableBuilding : MonoBehaviour
    {
        [SerializeField] private Vector2Int footprint = Vector2Int.one;
        [SerializeField, Range(0, 3)] private int turns;
        private bool externalAnimation;
        private Quaternion baseRotation;
        private bool capturedBaseRotation;
        public int Turns => turns;
        public Vector2Int Size => GridRotation.Size(footprint, turns);

        private void Awake()
        {
            if (!externalAnimation) ApplyVisual();
        }

        private void OnValidate()
        {
            footprint = Vector2Int.Max(Vector2Int.one, footprint);
            turns = GridRotation.Normalize(turns);
        }

        public void Configure(Vector2Int baseSize, int orientation, bool animatedByMap = false)
        {
            if (baseSize.x < 1 || baseSize.y < 1) throw new ArgumentOutOfRangeException(nameof(baseSize));
            footprint = baseSize;
            turns = GridRotation.Normalize(orientation);
            externalAnimation = animatedByMap;
            if (!externalAnimation) ApplyVisual();
        }

        // The map commits occupancy only if the proposed rectangle is legal.
        public bool TryRotate(Vector2Int origin, int direction, Func<RectInt, int, bool> tryOccupy)
        {
            if ((direction != 1 && direction != -1) || tryOccupy == null) return false;
            int next = GridRotation.Normalize(turns + direction);
            var bounds = new RectInt(origin, GridRotation.Size(footprint, next));
            if (!tryOccupy(bounds, next)) return false;
            turns = next;
            if (!externalAnimation) ApplyVisual();
            return true;
        }

        private void ApplyVisual()
        {
            if (!capturedBaseRotation)
            {
                baseRotation = transform.localRotation;
                capturedBaseRotation = true;
            }
            transform.localRotation = baseRotation * Quaternion.Euler(0f, 90f * turns, 0f);
        }
    }
}

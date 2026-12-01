using System.Collections.Generic;
using UnityEngine;

namespace Mirrorhold.E0
{
    // Scenery is cosmetic. Its mesh footprint follows the map grid without taking up a playable cell.
    public sealed class DistrictScenery
    {
        private readonly List<(MeshRenderer mesh, RectInt cells)> props = new List<(MeshRenderer, RectInt)>();
        private readonly HashSet<Vector2Int> approaches = new HashSet<Vector2Int>();

        public DistrictScenery(Transform root, float unit)
        {
            foreach (var mesh in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                var local = mesh.localBounds;
                var toGrid = root.worldToLocalMatrix * mesh.localToWorldMatrix;
                var min = Vector2Int.one * int.MaxValue;
                var max = Vector2Int.one * int.MinValue;
                for (int i = 0; i < 8; i++)
                {
                    var corner = new Vector3((i & 1) == 0 ? local.min.x : local.max.x,
                        (i & 2) == 0 ? local.min.y : local.max.y, (i & 4) == 0 ? local.min.z : local.max.z);
                    var point = toGrid.MultiplyPoint3x4(corner);
                    var cell = Vector2Int.FloorToInt(new Vector2(point.x, point.z) / unit);
                    min = Vector2Int.Min(min, cell);
                    max = Vector2Int.Max(max, cell);
                }
                props.Add((mesh, new RectInt(min, max - min + Vector2Int.one)));
            }
        }

        public void Refresh(DistrictBoard board)
        {
            approaches.Clear();
            foreach (var plot in board.Plots)
                if (plot.HasEntrance) approaches.Add(plot.Approach);
            foreach (var prop in props)
            {
                bool clear = true;
                foreach (var cell in prop.cells.allPositionsWithin)
                {
                    if (board.Extent.Contains(cell) && board.At(cell) == null &&
                        board.StreetAt(cell) == Street.None && !approaches.Contains(cell)) continue;
                    clear = false;
                    break;
                }
                prop.mesh.forceRenderingOff = !clear;
            }
        }
    }
}

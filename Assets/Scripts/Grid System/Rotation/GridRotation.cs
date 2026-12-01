using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace Mirrorhold.Planning
{
    // Grid coordinates are (east, north). Positive quarter turns are clockwise when viewed from above.
    public static class GridRotation
    {
        public static int Normalize(int turns) => (turns % 4 + 4) % 4;

        public static Vector2Int Size(Vector2Int size, int turns) =>
            turns % 2 == 0 ? size : new Vector2Int(size.y, size.x);

        public static Vector2Int Direction(Vector2Int direction, int turns)
        {
            for (int i = 0; i < Normalize(turns); i++)
                direction = new Vector2Int(direction.y, -direction.x);
            return direction;
        }

        public static Vector2Int Cell(Vector2Int cell, Vector2Int size, int turns)
        {
            for (int i = 0; i < Normalize(turns); i++)
            {
                cell = new Vector2Int(cell.y, size.x - 1 - cell.x);
                size = new Vector2Int(size.y, size.x);
            }
            return cell;
        }

        // Read presses on the bound axis buttons. Releasing one key while holding the other is not a turn.
        public static int PressedTurn(InputAction axis)
        {
            if (!axis.enabled) return 0;
            int turn = 0;
            foreach (var control in axis.controls)
            {
                if (!(control is ButtonControl button) || !button.wasPressedThisFrame) continue;
                int index = axis.GetBindingIndexForControl(control);
                if (index < 0) continue;
                switch (axis.bindings[index].name)
                {
                    case "negative": turn--; break;
                    case "positive": turn++; break;
                }
            }
            return System.Math.Sign(turn);
        }
    }
}

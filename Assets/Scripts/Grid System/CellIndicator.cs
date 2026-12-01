using System;
using UnityEngine;

namespace Grid_System
{
    public class CellIndicator : MonoBehaviour
    {
        // Expects FollowMouseOnGrid component
        private FollowMouseOnGrid mouseFollowerComponent;

        private void Awake()
        {
            if (!TryGetComponent(out mouseFollowerComponent))
            {
                Debug.LogError("Failed to find FollowMouseOnGrid. Component required for CellIndicator to work.");
            }
        }

        // Start is called once before the first execution of Update after the MonoBehaviour is created
        void Start()
        {
            mouseFollowerComponent.mouseFollower.transform.localScale = mouseFollowerComponent.grid.cellSize;
        }

        // Update is called once per frame
        void Update()
        {
            mouseFollowerComponent.FollowMouse();
        }
    }
}
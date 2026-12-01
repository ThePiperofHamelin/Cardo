using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Mirrorhold.BuildingDescriptions
{
    [DisallowMultipleComponent, RequireComponent(typeof(RectTransform))]
    public sealed class BuildingHoverTooltip : MonoBehaviour
    {
        [SerializeField] private BuildingDescriptionCatalog catalog;
        [SerializeField, Tooltip("Defaults to the main camera.")] private Camera mapCamera;
        [SerializeField] private LayerMask pickingLayers = Physics.DefaultRaycastLayers;
        [SerializeField] private RectTransform panel;
        [SerializeField] private Text heading;
        [SerializeField] private Text body;
        [SerializeField, Min(1)] private float preferredWidth = 438f;

        public BuildingDescriptionCatalog Catalog => catalog;
        private const float Margin = 8f;
        private const float PointerGap = 16f;
        private RectTransform bounds;
        private Canvas canvas;
        private Func<Vector2, string> mapPicker;
        private Func<Vector2, BuildingCondition> conditionPicker;
        private BuildingCondition displayedCondition;
        private BuildingDescriptionCatalog.Entry displayed;
        private Vector2 lastBounds;
        private EventSystem eventSystem;
        private PointerEventData pointerEvent;
        private readonly List<RaycastResult> uiHits = new List<RaycastResult>();

        // Grid maps can supply their own hit test. Other maps use targets on colliders or their parents.
        public void SetMapPicker(Camera camera, Func<Vector2, string> picker, Func<Vector2, BuildingCondition> condition = null)
        {
            mapCamera = camera;
            mapPicker = picker;
            conditionPicker = condition;
        }

        private void Awake()
        {
            bounds = (RectTransform)transform;
            canvas = GetComponentInParent<Canvas>();
            panel.gameObject.SetActive(false);
        }

        private void OnDisable()
        {
            if (displayed != null) Clear();
        }

        private void LateUpdate()
        {
            var mouse = Mouse.current;
            if (!mapCamera) mapCamera = Camera.main;
            if (mouse == null || !mapCamera || !canvas || !catalog)
            {
                Clear();
                return;
            }

            Vector2 point = mouse.position.ReadValue();
            if (!mapCamera.pixelRect.Contains(point) || bounds.rect.width <= 2 * Margin || bounds.rect.height <= 2 * Margin)
            {
                Clear();
                return;
            }

            string key = mapPicker == null ? PickCollider(point) : mapPicker(point);
            var entry = catalog.Find(key);
            if (entry == null)
            {
                Clear();
                return;
            }

            var rootCanvas = canvas.rootCanvas;
            var uiCamera = rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : rootCanvas.worldCamera;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(bounds, point, uiCamera, out var local))
            {
                Clear();
                return;
            }

            Vector2 available = bounds.rect.size;
            var condition = conditionPicker?.Invoke(point) ?? BuildingCondition.AsFound;
            if (displayed != entry || condition != displayedCondition || available != lastBounds)
            {
                displayed = entry;
                lastBounds = available;
                heading.text = entry.Title;
                displayedCondition = condition;
                body.text = entry.Reading(condition);
                panel.gameObject.SetActive(true);
                panel.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, Mathf.Min(preferredWidth, available.x - 2 * Margin));
                LayoutRebuilder.ForceRebuildLayoutImmediate(panel);
                float scale = Mathf.Min(1f, (available.y - 2 * Margin) / Mathf.Max(1f, panel.rect.height));
                panel.localScale = Vector3.one * scale;
            }

            Vector2 cursor = local - bounds.rect.min;
            Vector2 size = panel.rect.size * panel.localScale.x;
            panel.anchoredPosition = new Vector2(Place(cursor.x, size.x, available.x), Place(cursor.y, size.y, available.y));
        }

        private static float Place(float cursor, float size, float available)
        {
            float position = cursor + PointerGap;
            if (position + size > available - Margin) position = cursor - PointerGap - size;
            return Mathf.Clamp(position, Margin, Mathf.Max(Margin, available - size - Margin));
        }

        private string PickCollider(Vector2 point)
        {
            var current = EventSystem.current;
            if (current)
            {
                if (current != eventSystem)
                {
                    eventSystem = current;
                    pointerEvent = new PointerEventData(current);
                }
                pointerEvent.position = point;
                current.RaycastAll(pointerEvent, uiHits);
                foreach (var hit in uiHits)
                    if (hit.module is GraphicRaycaster) return null;
            }

            if (!Physics.Raycast(mapCamera.ScreenPointToRay(point), out var worldHit, mapCamera.farClipPlane,
                    pickingLayers, QueryTriggerInteraction.Collide)) return null;
            var target = worldHit.collider.GetComponentInParent<BuildingDescriptionTarget>();
            return target && target.isActiveAndEnabled ? target.DescriptionKey : null;
        }

        private void Clear()
        {
            if (displayed == null) return;
            displayed = null;
            heading.text = string.Empty;
            body.text = string.Empty;
            panel.gameObject.SetActive(false);
        }
    }
}

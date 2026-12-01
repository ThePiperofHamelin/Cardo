using System;
using UnityEngine;
using UnityEngine.UI;

namespace Mirrorhold.Planning
{
    [DisallowMultipleComponent]
    public sealed class ApprovalSidebar : MonoBehaviour
    {
        [SerializeField] private RectTransform drawer, rowTemplate;
        [SerializeField] private Button tab;
        [SerializeField] private Text passing, count, access, direction, rowTitle, rowDetail, rowResult;
        [SerializeField] private Color passColor, openColor;
        [SerializeField, Min(.01f)] private float slideSeconds = .25f;
        public event Action<bool> VisibilityChanged;
        public event Action<float> OffsetChanged;
        private ApprovalProfile profile;
        private Text[] results = Array.Empty<Text>();
        private RectTransform[] rows = Array.Empty<RectTransform>();
        private bool open;
        private float progress;

        private void Awake()
        {
            tab.onClick.AddListener(Toggle);
            ResetDrawer();
        }

        public void Bind(ApprovalProfile configuration)
        {
            if (!configuration) throw new ArgumentNullException(nameof(configuration));
            configuration.Validate();
            foreach (var row in rows)
            {
                row.gameObject.SetActive(false);
                Destroy(row.gameObject);
            }
            profile = configuration;
            rows = new RectTransform[profile.Rules.Count];
            results = new Text[rows.Length];
            rowTemplate.gameObject.SetActive(false);
            float height = .74f / Mathf.Max(1, rows.Length);
            for (int i = 0; i < rows.Length; i++)
            {
                var rule = profile.Rules[i];
                var row = Instantiate(rowTemplate, rowTemplate.parent, false);
                rows[i] = row;
                row.name = "Criterion " + (i + 1);
                float top = .86f - i * height;
                row.anchorMin = new Vector2(0, top - height);
                row.anchorMax = new Vector2(1, top);
                row.GetChild(rowTitle.transform.GetSiblingIndex()).GetComponent<Text>().text = rule.Title;
                row.GetChild(rowDetail.transform.GetSiblingIndex()).GetComponent<Text>().text = rule.Explanation;
                results[i] = row.GetChild(rowResult.transform.GetSiblingIndex()).GetComponent<Text>();
                row.gameObject.SetActive(true);
            }
            access.gameObject.SetActive(profile.RequireVehicleAccess);
            Show(profile.Evaluate(ApprovalCriterion.None, false));
        }

        public void SetTabLabel(string label) => tab.transform.Find("Label").GetComponent<Text>().text = label;

        public void Show(SurfaceApproval approval, System.Collections.Generic.IReadOnlyList<int> scores = null)
        {
            passing.text = approval.Count + "/" + rows.Length;
            count.text = approval.Count + " / " + rows.Length + " criteria pass     ·     " + profile.RequiredCount + " required";
            for (int i = 0; i < results.Length; i++)
            {
                bool passed = approval.Meets(profile.Rules[i].Criterion);
                results[i].text = scores == null ? (passed ? "PASS" : "OPEN") : scores[i] + "/100";
                results[i].color = passed ? passColor : openColor;
            }
            access.text = approval.VehicleAccess ? "Connected · A road tile sits directly in front of every vehicle entrance." : "Disconnected · Each vehicle entrance needs a road tile directly ahead.";
        }

        public void OpenDrawer() { if (!open) Toggle(); }

        private void Toggle()
        {
            open = !open;
            direction.text = open ? "›" : "‹";
            drawer.gameObject.SetActive(open || progress > 0f);
        }

        private void Update()
        {
            float target = open ? 1f : 0f;
            if (progress == target) return;
            progress = Mathf.MoveTowards(progress, target, Time.unscaledDeltaTime / slideSeconds);
            drawer.anchoredPosition = Vector2.left * (drawer.rect.width * Mathf.SmoothStep(0f, 1f, progress));
            OffsetChanged?.Invoke(drawer.anchoredPosition.x);
            if (progress == 0f) drawer.gameObject.SetActive(false);
            if (progress == target) VisibilityChanged?.Invoke(open);
        }

        public void ResetDrawer()
        {
            open = false;
            progress = 0f;
            drawer.anchoredPosition = Vector2.zero;
            drawer.gameObject.SetActive(false);
            direction.text = "‹";
            OffsetChanged?.Invoke(0f);
        }

        public bool BlocksPointer(Vector2 point)
        {
            var canvas = tab.GetComponentInParent<Canvas>().rootCanvas;
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            return RectTransformUtility.RectangleContainsScreenPoint((RectTransform)tab.transform, point, camera)
                || (drawer.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(drawer, point, camera));
        }
    }
}

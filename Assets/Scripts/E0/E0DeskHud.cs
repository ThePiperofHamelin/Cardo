using System;
using UnityEngine;
using UnityEngine.UI;
using Mirrorhold.Planning;

namespace Mirrorhold.E0
{
    public sealed partial class E0DeskHud : MonoBehaviour
    {
        public static readonly Rect MapViewport = Rect.MinMaxRect(0f, 0f, 1f, .925f);
        // Leave the upper drawer handle and lower instruction text clear in the comparison.
        public static readonly Rect LayerComparisonArea = Rect.MinMaxRect(.03f, .218f, .97f, .974f);
        private const float PromptTop = .215f;
        public Button SubmitPlan { get; private set; }
        private Text _submitLabel;
        public Button Secondary { get; private set; }
        public RectTransform HoverArea { get; private set; }

        private Font _font;
        private RectTransform _canvas;
        private CanvasGroup _hints;
        private GameObject _cinema, _heading;
        private Image _filmFade;
        private Text _filmCaption;
        private ApprovalSidebar _sidebar;
        private Text _layer, _task, _prompt, _footer;
        private readonly Text[] _tags = new Text[3];
        private static Color ColorOf(string hex)
        {
            ColorUtility.TryParseHtmlString(hex, out Color c);
            return c;
        }

        private static readonly Color Dark = ColorOf("#283A3C"), Paper = ColorOf("#F1EEE5"), Muted = ColorOf("#50615E"), Green = ColorOf("#35624D"), Rust = ColorOf("#874F38"), Light = ColorOf("#E8EADF");
        private static RectTransform Area(string name, Transform parent, float x1, float y1, float x2, float y2, float left = 0, float bottom = 0, float right = 0, float top = 0)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(x1, y1);
            rect.anchorMax = new Vector2(x2, y2);
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, -top);
            return rect;
        }

        private static Image Fill(RectTransform rect, Color color, bool interactive = false)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = interactive;
            return image;
        }

        private Text Caption(RectTransform rect, string content, int size, Color color, TextAnchor align = TextAnchor.MiddleLeft)
        {
            var label = rect.gameObject.AddComponent<Text>();
            label.font = _font;
            label.text = content;
            label.color = color;
            label.fontSize = size;
            label.fontStyle = FontStyle.Normal;
            label.alignment = align;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = Mathf.Max(10, size - 6);
            label.resizeTextMaxSize = size;
            label.raycastTarget = false;
            return label;
        }

        private Button MakeButton(RectTransform rect, string title, Color background, Color foreground, Action click, out Text label)
        {
            Image image = Fill(rect, background, true);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            var colors = button.colors;
            colors.highlightedColor = new Color(.90f, .95f, .91f);
            colors.pressedColor = new Color(.75f, .83f, .78f);
            colors.disabledColor = new Color(.72f, .72f, .70f, .8f);
            button.colors = colors;
            button.onClick.AddListener(() => click());
            label = Caption(Area("Label", rect, 0, 0, 1, 1, 7, 0, 7, 0), title, 17, foreground, TextAnchor.MiddleCenter);
            return button;
        }

        private Text Hint(RectTransform rect, int size, TextAnchor align)
        {
            var text = Caption(rect, "", size, Color.white, align);
            var edge = rect.gameObject.AddComponent<Outline>();
            edge.effectColor = new Color(.08f, .12f, .13f, .95f);
            edge.effectDistance = new Vector2(1.25f, -1.25f);
            return text;
        }

        public void Initialize(Action submit, Action secondary, Action<bool> criteriaVisibility, GameObject cinemaPrefab, Font regularFont, ApprovalSidebar sidebarPrefab, ApprovalProfile profile, string replayLabel = "Replay E0")
        {
            var root = new GameObject("Council desk", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.transform.SetParent(transform, false);
            _canvas = root.GetComponent<RectTransform>();
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            scaler.matchWidthOrHeight = .55f;
            _font = regularFont;
            _cinema = Instantiate(cinemaPrefab, _canvas, false);
            _cinema.name = "Traffic cinema";
            _cinema.SetActive(false);
            if (criteriaVisibility != null)
            {
                _filmFade = Fill(Area("Underground transition", _cinema.transform, 0, 0, 1, 1), Color.clear);
                _filmCaption = Hint(Area("Incident caption", _cinema.transform, .10f, .03f, .90f, .14f), 22, TextAnchor.MiddleCenter);
            }
            var hints = Area("Operation hints", _canvas, 0, 0, 1, 1);
            _hints = hints.gameObject.AddComponent<CanvasGroup>();
            _hints.blocksRaycasts = false;
            _hints.interactable = false;
            var heading = Area("Map heading", _canvas, 0, MapViewport.yMax, 1, 1);
            _heading = heading.gameObject;
            Fill(heading, Dark);
            Caption(Area("Title", heading, 0, 0, .52f, 1, 18), "Mirrorhold Local Council", 22, Paper, TextAnchor.MiddleLeft);
            _layer = Caption(Area("Layer", heading, .55f, 0, 1, 1, 0, 0, 18), "", 16, Light, TextAnchor.MiddleRight);
            _footer = Hint(Area("Controls", hints, 0, 0, .82f, .06f, 16, 2, 8, 2), 15, TextAnchor.MiddleLeft);
            Secondary = MakeButton(Area("Replay", _canvas, .83f, .005f, 1, .056f, 2, 0, 12, 0), replayLabel, Light, Dark, secondary, out _);
            var brief = Area("Tutorial instructions", hints, 0, .06f, 1, PromptTop);
            _task = Hint(Area("Instruction title", brief, 0, .54f, .76f, 1, 18), 23, TextAnchor.MiddleLeft);
            _prompt = Hint(Area("Instruction", brief, 0, .02f, 1, .57f, 18, 2, 16, 0), 20, TextAnchor.UpperLeft);
            SubmitPlan = MakeButton(Area("Submit plan", _canvas, .78f, .096f, 1, .177f, 0, 0, 12, 0), "Submit plan", Dark, Paper, submit, out _submitLabel);
            for (int i = 0; i < _tags.Length; i++)
            {
                var tag = Area("Map annotation", hints, 0, 0, 0, 0);
                tag.pivot = new Vector2(.5f, 0);
                tag.sizeDelta = new Vector2(150, 22);
                _tags[i] = Hint(Area("Name", tag, 0, 0, 1, 1, 3, 0, 3, 0), 15, TextAnchor.MiddleCenter);
            }
            HoverArea = Area("Building hover area", _canvas, 0, PromptTop, 1, MapViewport.yMax, top: 52);
            _sidebar = Instantiate(sidebarPrefab, _canvas, false);
            _sidebar.Bind(profile);
            if (criteriaVisibility != null) _sidebar.SetTabLabel("Assessment");
            _sidebar.VisibilityChanged += criteriaVisibility;
            _sidebar.OffsetChanged += x => HoverArea.offsetMax = new Vector2(x, HoverArea.offsetMax.y);
        }

        private void Update()
        {
            if (_canvas.gameObject.activeInHierarchy)
                _hints.alpha = .86f + .14f * Mathf.Cos(Time.unscaledTime * (2f * Mathf.PI / 1.8f));
        }

        public void SetLayerSwitch(Action toggle)
        {
            _layer.raycastTarget = true;
            var button = _layer.gameObject.AddComponent<Button>();
            button.targetGraphic = _layer;
            button.onClick.AddListener(() => toggle());
        }

        public void OpenAssessment() => _sidebar.OpenDrawer();
        public void ResetDrawer() => _sidebar.ResetDrawer();

        public bool BlocksMapPointer(Vector2 position) =>
            (NotebookOpen && RectTransformUtility.RectangleContainsScreenPoint(notebook, position)) ||
            RewindUiContains(position) || _sidebar.BlocksPointer(position) ||
            (SubmitPlan.gameObject.activeSelf && RectTransformUtility.RectangleContainsScreenPoint((RectTransform)SubmitPlan.transform, position)) ||
            (Secondary.gameObject.activeSelf && RectTransformUtility.RectangleContainsScreenPoint((RectTransform)Secondary.transform, position));

        public void Annotation(int index, Camera camera, Vector3 world, string label)
        {
            Text t = _tags[index];
            Vector3 screen = camera.WorldToScreenPoint(world);
            Rect map = camera.pixelRect;
            bool visible = label != null && screen.z > 0 && map.Contains(screen) && screen.y + 22f * _canvas.lossyScale.y < map.yMax;
            var rect = (RectTransform)t.transform.parent;
            rect.gameObject.SetActive(visible);
            if (!visible)
                return;
            rect.position = new Vector3(screen.x, screen.y, 0);
            t.text = label;
        }

        public void PresentBoard(SurfaceApproval approval, MapLayer layer, bool inCinema, bool canEdit, string feedback, E0KeyBindings keys)
        {
            _cinema.SetActive(inCinema);
            _heading.SetActive(!inCinema);
            _hints.gameObject.SetActive(!inCinema);
            _sidebar.Show(approval);
            _layer.text = layer == MapLayer.Separated ? "Layer cross-section" : layer == MapLayer.Inner ? "Inner layer · Underground survey" : "Outer layer · Surface plan";
            string ccw = keys.Label(E0Command.RotateLeft), cw = keys.Label(E0Command.RotateRight);
            string pan = string.Concat(keys.Label(E0Command.PanUp), keys.Label(E0Command.PanLeft),
                keys.Label(E0Command.PanDown), keys.Label(E0Command.PanRight));
            string turns = canEdit ? $"     {ccw} / {cw}   Rotate" : "";
            string zoomIn = keys.Label(E0Command.ZoomIn), zoomOut = keys.Label(E0Command.ZoomOut);
            string zoom = (zoomIn == "Plus" ? "+" : zoomIn) + " / " + (zoomOut == "Minus" ? "−" : zoomOut);
            string controls = $"{pan}   Pan{turns}     Ctrl {zoom}   Zoom     {keys.Label(E0Command.Pause)}   Pause";
            if (layer == MapLayer.Separated) controls = $"Ctrl {zoom}   Zoom{turns}     Shift   Return to outer layer     {keys.Label(E0Command.Pause)}   Pause";
            _footer.text = string.IsNullOrEmpty(feedback) ? controls : feedback;

        }

        public void PresentIncidentFilm(E0Session s)
        {
            if (!_filmCaption) return;
            if (s.Step == TutorialStep.EndingPreview)
            {
                _filmFade.color = Color.clear;
                _filmCaption.text = RoundCaption(s.Submitted, s.Elapsed < 2f);
                return;
            }
            float t = s.Elapsed;
            bool incident = s.Step == TutorialStep.Incident;
            float fade = incident ? 1f - Mathf.SmoothStep(0,1,Mathf.Abs(t-E0Session.RevealSeconds)/.42f) : 0;
            _filmFade.color = new Color(0,0,0,fade);
            _filmCaption.text = !incident ? "Traffic preview" : s.Underground
                ? "Beneath the approved layout, the old water main has failed."
                : "A neglected water main gives way. The road above it cracks and sinks.";
        }

        public void SetInstructions(string title, string prompt, bool showSubmit, bool canSubmit, bool showReplay)
        {
            _task.text = title;
            _prompt.text = prompt;
            _prompt.rectTransform.anchorMax = new Vector2(showSubmit ? .77f : 1f, .57f);
            SubmitPlan.gameObject.SetActive(showSubmit);
            SubmitPlan.interactable = canSubmit;
            Secondary.gameObject.SetActive(showReplay);
        }

        public void Refresh(E0Session s, string selected, string feedback, E0KeyBindings keys)
        {
            UpdateNotebook(s);
            var approval = s.Approval;
            PresentBoard(approval, s.Layer, s.InCinema, s.CanEdit, feedback, keys);
            if (s.Round != null)
            {
                RefreshRewind(s, selected, feedback, keys);
                return;
            }
            if (s.InCinema) PresentIncidentFilm(s);
            string ccw = keys.Label(E0Command.RotateLeft), cw = keys.Label(E0Command.RotateRight);

            string title, prompt;
            switch (s.Step)
            {
                case TutorialStep.OpenCriteria:
                    title = "Review the approval criteria";
                    prompt = "Open Assessment on the right. Your plan needs " + s.Profile.RequiredCount + " of " +
                        s.Profile.Rules.Count + " checks and road access for every vehicle entrance.";
                    break;
                case TutorialStep.ReadCriteria:
                    title = "Read the four approval checks";
                    prompt = "Housing already passes. Read each rule, then close Assessment or select a building to locate the vehicle entrances.";
                    break;
                case TutorialStep.VehicleEntrances:
                    title = "Vehicle entrances";
                    prompt = "The flashing yellow blocks mark vehicle entrances. An entrance connects automatically when it faces an adjacent road. Select a building to continue.";
                    break;
                case TutorialStep.RotateWarehouse:
                    title = "Rotate the warehouse";
                    prompt = $"Select the warehouse. Tap {ccw} to turn 90° counterclockwise or {cw} to turn 90° clockwise. Face the entrance toward the main road.";
                    break;
                case TutorialStep.ExchangeMarket:
                    title = s.RotationAward == ApprovalCriterion.None ? "Exchange the market" :
                        s.Profile.Names(s.RotationAward) + " condition met  ·  Exchange";
                    prompt = selected == s.Board.Layout.market ? "Click the outlined north plot to exchange it with the market." :
                        "Drag the market onto the north residential plot, or select the market and then click the plot.";
                    break;
                case TutorialStep.Submit:
                    title = "Submit the plan";
                    prompt = approval.Approved ? "Your tutorial exchange is complete. Submit the plan to preview traffic." :
                        "Check Assessment. Restore the required passes and road connections to submit.";
                    break;
                case TutorialStep.TrafficPreview:
                    title = "Traffic preview";
                    prompt = "Watch the two vehicles pass through the T-junction.";
                    break;
                case TutorialStep.Incident:
                    title = "Water main failure";
                    prompt = "";
                    break;
                default:
                    title = s.Layer == MapLayer.Inner ? "Underground survey · 2 / 3" :
                        s.Layer == MapLayer.Separated ? "Inspect the layer stack · 3 / 3" :
                        s.LayerLessonComplete ? "Layer survey complete" : "Inspect the district · 1 / 3";
                    string observation = s.Layer == MapLayer.Separated && s.IncidentCell.HasValue ? "Trace the cracked road down to the failed water main. " :
                        s.Layer == MapLayer.Inner && s.IncidentCell.HasValue ? "The red main has failed beneath the cracked road. " : "";
                    string next = s.Layer == MapLayer.Inner && !s.LayerLessonComplete
                        ? "Press Shift to lift the surface and see both layers." : MapLayerView.NextHint(s.Layer);
                    string editing = s.SurfaceVisible ? "Select a surface building to rotate it, or drag a movable parcel. " : "";
                    prompt = observation + editing + next;
                    break;
            }
            bool canRewind = s.ReadyToRewind;
            _submitLabel.text = canRewind ? "Rewind district" : "Submit plan";
            if (canRewind) prompt = "Choose Rewind district to start free planning. Edits cost no points and can be repeated. Replay E0 restarts the tutorial.";
            SetInstructions(title, prompt, s.Step == TutorialStep.Submit || canRewind, canRewind || approval.Approved, s.LayerLessonComplete);
        }
    }
}

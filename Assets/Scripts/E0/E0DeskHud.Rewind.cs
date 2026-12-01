using System;
using UnityEngine;
using UnityEngine.UI;
using Mirrorhold.Planning;

namespace Mirrorhold.E0
{
    public sealed partial class E0DeskHud
    {
        private Button _recordTab, _sign;
        private RectTransform _records;
        private Text _recordText, _caseTitle;
        private int _case;
        public bool ShowFreightOverlay => _records && _records.gameObject.activeInHierarchy && _case == 0;
        private E0Session _roundSession;

        public void OpenRewindDesk(E0Session session, Action sign)
        {
            _roundSession = session;
            _sidebar.Bind(session.Profile);
            _sidebar.SetTabLabel("Assessment");
            ResetDrawer();
            if (!_recordTab)
            {
                _recordTab = MakeButton(Area("Survey records", _canvas, 0, .86f, .17f, .917f, 8, 0, 0, 0),
                    "Field notes", Dark, Paper, () => _records.gameObject.SetActive(!_records.gameObject.activeSelf), out _);
                _records = Area("Survey file", _canvas, 0, .48f, .33f, .857f, 8);
                Fill(_records, new Color(.14f, .20f, .20f, .97f), true);
                _caseTitle = Caption(Area("Subject", _records, .04f, .76f, .97f, .98f), "", 21, Paper);
                _recordText = Caption(Area("Findings", _records, .04f, .23f, .96f, .76f), "", 17, Paper, TextAnchor.UpperLeft);
                MakeButton(Area("Previous record", _records, .04f, .04f, .35f, .20f), "Previous", Light, Dark,
                    () => OpenRecord((_case + 3) % 4), out _);
                MakeButton(Area("Next record", _records, .65f, .04f, .96f, .20f), "Next", Light, Dark,
                    () => OpenRecord((_case + 1) % 4), out _);
                _sign = MakeButton(Area("Sign yard transfer", _canvas, .545f, .009f, .815f, .063f),
                    "Sign reserve store transfer", Rust, Paper, sign, out _);
            }
            _records.gameObject.SetActive(false);
            OpenRecord(0);
        }

        private void OpenRecord(int index)
        {
            _case = index;
            _caseTitle.text = new[] { "F7  /  Freight crossing", "West yard  /  Worker housing",
                "L9  /  Water survey", "Register  /  Reserve store" }[index];
            _recordText.text = _roundSession.Round.Note(index);
        }

        private bool RewindUiContains(Vector2 pos)
        {
            bool Contains(Component ui) => ui && ui.gameObject.activeInHierarchy &&
                RectTransformUtility.RectangleContainsScreenPoint((RectTransform)ui.transform, pos);
            return Contains(_recordTab) || Contains(_records) || Contains(_sign);
        }

        private void RefreshRewind(E0Session s, string selected, string feedback, E0KeyBindings keys)
        {
            var planning = s.Step == TutorialStep.Replanning;
            var report = s.Step == TutorialStep.EndingReview;
            var a = planning ? s.Round.Assessment : s.Submitted;
            _sidebar.Show(s.Profile.Evaluate(a.Marks, true), new[] { a.Traffic, a.Housing, a.Drainage, a.Service });
            _recordTab.gameObject.SetActive(planning);
            if (!planning) _records.gameObject.SetActive(false);
            if (_records.gameObject.activeSelf) OpenRecord(_case);
            _sign.gameObject.SetActive(planning && s.Round.StoreInYard && !s.Round.Signed);
            _submitLabel.text = report ? "Rewind district" : "Submit plan";
            if (s.InCinema) PresentIncidentFilm(s);
            string title = report ? EndingTitle(a.Ending) : selected == null ? "The second survey" :
                s.Round.NameOf(selected);
            string prompt = report ? RoundCaption(a, false) : FreePlanHint(s, selected, keys);
            if (s.InspectingDrivers)
            {
                title = s.ShowDriverQuestion ? "Can the drivers see each other before they reach the junction?" : string.Empty;
                prompt = string.Empty;
            }
            SetInstructions(title, prompt, planning || report, true, false);
            if (planning && string.IsNullOrEmpty(feedback) && s.Round.TransferNote != null)
                _footer.text = s.Round.TransferNote;
        }

        private static string FreePlanHint(E0Session session, string selected, E0KeyBindings keys)
        {
            string turns = keys.Label(E0Command.RotateLeft) + " / " + keys.Label(E0Command.RotateRight);
            if (session.Layer == MapLayer.Inner)
                return $"Select the L9 junction. Use {turns} to turn the valve and trace the water supply.";

            if (!session.Board.TryFind(selected, out var plot))
                return "Edits cost no points. Try as many layouts as you like. Select a building to see what you can change.";

            string partner = session.Round.Partner(selected);
            string rotation = plot.Definition.rotatable ? $"Use {turns} to rotate. " : "";
            if (partner != null)
                return rotation + $"Drag onto {session.Round.NameOf(partner)}, or click it to exchange. You can swap back.";
            if (plot.Definition.rotatable)
                return $"This building stays on its site. Use {turns} to rotate it.";
            return "This site is fixed. Select another building to make a change.";
        }

        public static string EndingTitle(RewindEnding ending) => ending switch
        {
            RewindEnding.E1Collision => "Two trucks collide",
            RewindEnding.E2Factory => "Factory accident",
            RewindEnding.UndergroundEcho => "Underground echo",
            RewindEnding.E3Sacrifice => "Local sacrifice",
            RewindEnding.E4Safe => "The district holds",
            _ => "Planning review"
        };

        private static string RoundCaption(RewindAssessment a, bool lead)
        {
            switch (a.Ending)
            {
                case RewindEnding.E1Collision:
                    return lead ? "Two freight vehicles approach F7 at the same time." :
                        "The awning hid the crossing. The vehicles collided, and fire reached the warehouse and factory.";
                case RewindEnding.E2Factory:
                    string cause = !a.WestDock ? "The factory still loads onto the freight lane." :
                        !a.EscapeRoute ? "The workers have no safe way out." : "The factory has lost its water supply.";
                    return lead ? cause : cause + " The old store remained in use. The fire spread through the works.";
                case RewindEnding.UndergroundEcho:
                    return lead ? "The old main is carrying water beneath the weight of the garage." :
                        "A tremor follows the old waterway. The square drops and water comes up through the ramp.";
                case RewindEnding.E3Sacrifice:
                    return lead ? "The signed transfer places the reserve store inside the walled yard." :
                        "The fire stopped at the yard walls. The reserve store is gone. The rest of the district survived.";
                default:
                    return lead ? "The trucks pass without incident. The factory loads into its west yard." :
                        "The workers have a way out and the water reaches the pump. Morning comes to the market.";
            }
        }
    }
}

using Mirrorhold.Planning;
using UnityEngine;

namespace Mirrorhold.E0
{
    public enum TutorialStep
    {
        OpenCriteria,
        ReadCriteria,
        VehicleEntrances,
        RotateWarehouse,
        ExchangeMarket,
        Submit,
        TrafficPreview,
        Incident,
        Review,
        Replanning,
        EndingPreview,
        EndingReview
    }

    public sealed partial class E0Session
    {
        public const float TrafficSeconds = 4f;
        public const float RevealSeconds = 2.4f;
        public const float IncidentSeconds = 5.6f;
        public bool InCinema => Step == TutorialStep.TrafficPreview || Step == TutorialStep.Incident || Step == TutorialStep.EndingPreview;
        public DistrictBoard Board { get; private set; }
        public TutorialStep Step { get; private set; }
        public float Elapsed { get; private set; }
        public MapLayer Layer { get; private set; }
        public bool Underground => Layer == MapLayer.Inner;
        public bool SurfaceVisible => MapLayerView.ShowsSurface(Layer);
        public bool LayerLessonComplete { get; private set; }
        public bool FirstFreePlan { get; private set; }
        public bool InspectingDrivers { get; private set; }
        public bool ShowDriverQuestion { get; private set; }
        private bool _askedDriverQuestion;

        public bool InspectDrivers()
        {
            if (!FirstFreePlan || Step != TutorialStep.Replanning || !SurfaceVisible ||
                Round.WarehouseRoute.Length < 2 || Round.FactoryRoute.Length < 2) return false;
            if (InspectingDrivers) return true;
            InspectingDrivers = true;
            ShowDriverQuestion = !_askedDriverQuestion;
            _askedDriverQuestion = true;
            return true;
        }

        public void PutAwayDriverSight()
        {
            InspectingDrivers = false;
            ShowDriverQuestion = false;
        }
        public Vector2Int? IncidentCell { get; private set; }
        public ApprovalProfile Profile { get; private set; }
        public SurfaceApproval Approval => Round == null ? PlanReview.Surface(Board, Profile) : Profile.Evaluate(Round.Assessment.Marks, true);
        public ApprovalCriterion RotationAward { get; private set; }
        public bool CanEdit => (Step >= TutorialStep.RotateWarehouse && Step <= TutorialStep.Submit) ||
            Step == TutorialStep.Replanning || Step == TutorialStep.Review && SurfaceVisible;
        private ApprovalCriterion _rotationGoal;
        private bool _exchanged;
        private E0Layout Map => Board.Layout;

        public E0Session(E0Layout map, ApprovalProfile profile = null)
        {
            Profile = profile ? profile : PlanReview.DefaultProfile;
            Profile.Validate();
            Board = new DistrictBoard(map);
        }

        public bool Rotate(string id, out string message) => Rotate(id, 1, out message);

        public void ViewedCriteria()
        {
            if (Step == TutorialStep.OpenCriteria) Step = TutorialStep.ReadCriteria;
        }

        public void FinishBriefing()
        {
            if (Step == TutorialStep.ReadCriteria) Step = TutorialStep.VehicleEntrances;
        }

        public void ViewedEntrances()
        {
            if (Step == TutorialStep.VehicleEntrances) Step = TutorialStep.RotateWarehouse;
        }

        public bool Rotate(string id, int direction, out string message)
        {
            if (Step == TutorialStep.Replanning)
            {
                bool turned = Round.Turn(id, direction, Layer, out message);
                if (turned && id == Map.market) ShowDriverQuestion = false;
                return turned;
            }
            if (!CanEdit || string.IsNullOrEmpty(id))
            {
                message = Step == TutorialStep.OpenCriteria ? "Open Assessment on the right." : "Select a building to rotate.";
                return false;
            }

            // Exploring the submitted layout cannot restart the tutorial or change the recorded incident.
            if (Step == TutorialStep.Review) return Board.TryRotate(id, direction, out message);

            var before = Approval.Passed;
            if (!Board.TryRotate(id, direction, out message))
                return false;
            var after = Approval.Passed;
            if (_rotationGoal == ApprovalCriterion.None)
                _rotationGoal = after & ~before;
            if (_rotationGoal == ApprovalCriterion.None)
                return true;

            RotationAward = after & _rotationGoal;
            if (RotationAward != _rotationGoal)
            {
                Step = TutorialStep.RotateWarehouse;
                message = Profile.Names(_rotationGoal & ~after) + " condition lost. Turn back to restore it.";
            }
            else if (Step == TutorialStep.RotateWarehouse)
            {
                Step = _exchanged ? TutorialStep.Submit : TutorialStep.ExchangeMarket;
                message = Profile.Names(RotationAward) + " condition met.";
            }
            return true;
        }

        public bool CanDrag(string id)
        {
            if (!SurfaceVisible || !Board.TryFind(id, out var plot)) return false;
            if (Step == TutorialStep.Review) return plot.Definition.movable;
            if (Step == TutorialStep.Replanning) return Round.Partner(id) != null;
            return Step == TutorialStep.ExchangeMarket && id == Map.market;
        }

        public bool CanExchange(string source, string target)
        {
            if (!SurfaceVisible || !Board.TryFind(source, out _) || !Board.TryFind(target, out _)) return false;
            if (Step == TutorialStep.Review) return Board.CanSwap(source, target, out _, true);
            if (Step == TutorialStep.Replanning) return Round.CanExchange(source, target);
            return Step == TutorialStep.ExchangeMarket && source == Map.market && target == Map.exchangePlot &&
                Board.CanSwap(source, target, out _);
        }

        public bool MoveReviewPlot(string id, Vector2Int origin, out string message)
        {
            if (Step == TutorialStep.Review && CanDrag(id)) return Board.TryMove(id, origin, out message);
            message = "Choose a movable surface plot.";
            return false;
        }

        public bool Exchange(string source, string target, out string message)
        {
            if (Step == TutorialStep.Review && SurfaceVisible)
            {
                if (Board.TryFind(source, out _) && Board.TryFind(target, out _))
                    return Board.TrySwap(source, target, out message, true);
                message = "Choose another movable parcel or drag to a clear footprint.";
                return false;
            }
            if (Step == TutorialStep.Replanning && SurfaceVisible)
            {
                if (!Round.Exchange(source, target, out message)) return false;
                PutAwayDriverSight();
                return true;
            }
            if (Step != TutorialStep.ExchangeMarket || source != Map.market || target != Map.exchangePlot)
            {
                message = "Exchange the market with the outlined north residential plot.";
                return false;
            }

            if (!Board.TrySwap(source, target, out message))
                return false;
            if (Approval.Service)
            {
                _exchanged = true;
                Step = TutorialStep.Submit;
            }
            return true;
        }

        public bool Submit(out string message)
        {
            if (Step == TutorialStep.Replanning)
            {
                var snapshot = Round.Assessment;
                if (snapshot.Ending == RewindEnding.Rejected)
                {
                    message = $"Returned for revision. {snapshot.PassCount}/4 reach 60. Open Assessment to see the scores.";
                    return false;
                }
                PutAwayDriverSight();
                Submitted = snapshot;
                Step = TutorialStep.EndingPreview;
                Layer = MapLayer.Outer;
                Elapsed = 0;
                message = string.Empty;
                return true;
            }
            if (Step != TutorialStep.Submit || !Approval.Approved)
            {
                message = "Submission needs " + Profile.RequiredCount + " approvals" + (Profile.RequireVehicleAccess ? " and connected vehicle entrances." : ".");
                return false;
            }

            Step = TutorialStep.TrafficPreview;
            Elapsed = 0;
            message = string.Empty;
            return true;
        }

        public void Advance(float seconds)
        {
            if (!InCinema) return;
            Elapsed += Mathf.Max(0, seconds);
            if (Step == TutorialStep.EndingPreview)
            {
                if (Elapsed >= EndingSeconds)
                {
                    Step = TutorialStep.EndingReview;
                    RememberStreet();
                }
                return;
            }
            if (Step == TutorialStep.TrafficPreview && Elapsed >= TrafficSeconds)
            {
                Elapsed -= TrafficSeconds;
                IncidentCell = PlanReview.ExposedGarageCell(Board);
                Step = IncidentCell.HasValue ? TutorialStep.Incident : TutorialStep.Review;
            }
            if (Step == TutorialStep.Incident)
            {
                if (Elapsed >= RevealSeconds) Layer = MapLayer.Inner;
                if (Elapsed >= IncidentSeconds)
                {
                    Step = TutorialStep.Review;
                    RememberStreet();
                }
            }
        }

        public const float EndingSeconds = 5f;
        public RewindPlan Round { get; private set; }
        public RewindAssessment Submitted { get; private set; }
        public bool ReadyToRewind => Step == TutorialStep.Review && LayerLessonComplete || Step == TutorialStep.EndingReview;

        public bool BeginRewind(E0Layout layout, ApprovalProfile profile)
        {
            if (!ReadyToRewind) return false;
            var plan = new RewindPlan(layout);
            profile.Validate();
            FirstFreePlan = Round == null;
            PutAwayDriverSight();
            Round = plan;
            Board = plan.Board;
            Profile = profile;
            Elapsed = 0;
            IncidentCell = null;
            Layer = MapLayer.Outer;
            Step = TutorialStep.Replanning;
            return true;
        }

        public bool ChangeLayer()
        {
            if (Step != TutorialStep.Review && Step != TutorialStep.Replanning) return false;
            var next = MapLayerView.Next(Layer);
            if (!SurfaceVisible || !MapLayerView.ShowsSurface(next)) PutAwayDriverSight();
            Layer = next;
            if (Layer == MapLayer.Outer) LayerLessonComplete = true;
            return true;
        }
    }
}

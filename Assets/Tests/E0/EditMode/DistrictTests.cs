using System.Linq;
using NUnit.Framework;
using Mirrorhold.Planning;
using UnityEditor;
using UnityEngine;

namespace Mirrorhold.E0.Tests
{
    public sealed class DistrictTests
    {
        private E0Layout _map;
        private DistrictBoard _board;
        [SetUp]
        public void SetUp()
        {
            _map = E0Layout.Read(AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/E0/E0District.json"));
            _board = new DistrictBoard(_map);
        }

        [Test]
        public void AlternateProfileChangesTheSameVerdictUsedBySubmission()
        {
            var profile = ScriptableObject.CreateInstance<ApprovalProfile>();
            try
            {
                JsonUtility.FromJsonOverwrite("{\"requiredCount\":1,\"requireVehicleAccess\":false,\"rules\":[{\"Criterion\":2,\"Title\":\"Homes\"}]}", profile);
                var session = new E0Session(_map, profile);
                Assert.AreEqual(1, session.Approval.Count);
                Assert.IsTrue(session.Approval.Approved);
                var other = profile.Evaluate(ApprovalCriterion.Transport, true);
                Assert.IsFalse(other.Approved);
                Assert.AreEqual(ApprovalCriterion.None, other.Passed);
                Assert.IsTrue(profile.Evaluate(ApprovalCriterion.Housing, false).Approved);
                Assert.AreEqual("Homes", profile.Names(ApprovalCriterion.Housing));
            }
            finally { Object.DestroyImmediate(profile); }
        }

        [Test]
        public void InitialSurfaceApprovalsAndGarageRiskMatchTheComposition()
        {
            var a = PlanReview.Surface(_board);
            Assert.That(a.Count, Is.EqualTo(1));
            Assert.IsTrue(a.Housing && a.VehicleAccess);
            Assert.IsFalse(a.Transport || a.Drainage || a.Service || a.Approved);
            Assert.That(_board.At(_map.drain.Cell).Id, Is.EqualTo(_map.market));
            Assert.That(PlanReview.ExposedGarageCell(_board), Is.EqualTo(new Vector2Int(10, 5)));
            Assert.That(_map.drain.Cell, Is.Not.EqualTo(PlanReview.ExposedGarageCell(_board)));
            Assert.IsTrue(PlanReview.SightlineClear(_board));
        }

        [Test]
        public void CompositionPlacesTheSurfaceAndUtilityNodesOnTheSameGrid()
        {
            Plot factory = _board.Find("factory"), warehouse = _board.Find(_map.warehouse);
            Assert.AreEqual(new RectInt(0, 0, 18, 14), _board.Extent);
            int roads = 0;
            foreach (var cell in _board.Extent.allPositionsWithin)
                if (_board.StreetAt(cell) != Street.None) roads++;
            Assert.AreEqual(40, roads);
            Assert.AreEqual(new RectInt(15, 2, 3, 3), factory.Bounds);
            Assert.AreEqual(new Vector2Int(16, 5), factory.Approach);
            Assert.AreEqual(Street.Local, _board.StreetAt(factory.Approach));
            Assert.AreEqual(new RectInt(6, 0, 3, 3), _board.Find(_map.market).Bounds);
            Assert.AreEqual(new RectInt(2, 7, 3, 3), _board.Find(_map.exchangePlot).Bounds);
            Assert.AreEqual("factory", _board.At(_map.oldChannel[0].Cell).Id);
            Assert.AreEqual("square", _board.At(_map.bypass[0].Cell).Id);
            Assert.AreEqual("market-court", _board.At(_map.bypassAccess.Cell).Id);
            Assert.AreEqual("pump", _board.At(_map.collector.Last().Cell).Id);
            Assert.AreEqual(_map.drain.Cell, _map.collector[0].Cell);
            Assert.AreEqual(_map.oldChannel.Last().Cell, _map.bypass.Last().Cell);
            Assert.IsFalse(_board.HasWaterway(_map.bypassAccess.Cell), "A bypass crossing does not join the old channel.");
            Assert.That(factory.Definition.hazards, Is.Null.Or.Empty);
            Assert.That(warehouse.Definition.hazards.Length, Is.EqualTo(2));
            Assert.That(warehouse.Definition.hazards.All(b => b.hatched));
            Assert.AreNotEqual(Street.None, _board.StreetAt(_map.roadFailure.Cell));
            Assert.IsTrue(_board.HasWaterway(_map.roadFailure.Cell));
            Assert.IsTrue(_board.Extent.Contains(factory.Bounds.max - Vector2Int.one));
        }

        [Test]
        public void AllAuthoredCellsMapBackToExactlyOnePlot()
        {
            foreach (Plot p in _board.Plots)
            {
                foreach (Vector2Int c in p.Bounds.allPositionsWithin)
                {
                    Assert.AreSame(p, _board.At(c));
                    Assert.AreEqual(Street.None, _board.StreetAt(c));
                }
            }

            Assert.That(_board.Plots.Count(), Is.EqualTo(18));
        }

        [TestCase(-1, 10)]
        [TestCase(3, 12)]
        [TestCase(6, 8)]
        [TestCase(14, 25)]
        public void InvalidMovePreservesAllOccupiedCells(int x, int z)
        {
            Plot p = _board.Find(_map.exchangePlot);
            RectInt before = p.Bounds;
            Assert.IsFalse(_board.TryMove(p.Id, new Vector2Int(x, z), out _));
            Assert.AreEqual(before, p.Bounds);
            foreach (Vector2Int c in before.allPositionsWithin)
                Assert.AreSame(p, _board.At(c));
        }

        [Test]
        public void MovingAwayClearsEveryOldCellAndUncoversTheDrain()
        {
            Plot p = _board.Find(_map.market);
            RectInt before = p.Bounds;
            Assert.IsTrue(_board.TryMove(p.Id, new Vector2Int(6, 3), out _));
            foreach (Vector2Int c in before.allPositionsWithin)
                Assert.IsNull(_board.At(c));
            foreach (Vector2Int c in p.Bounds.allPositionsWithin)
                Assert.AreSame(p, _board.At(c));
            Assert.IsTrue(PlanReview.Surface(_board).Drainage);
        }

        [Test]
        public void RotatedRectangleAndOffCentreEntranceShareTheSamePivot()
        {
            var test = _map.buildings.Single(p => p.id == "clinic");
            test.x = 6;
            test.z = 3;
            test.width = 2;
            test.depth = 3;
            test.rotatable = true;
            test.entrance = "N";
            test.gateOffset = 0;
            _board = new DistrictBoard(_map);
            Plot p = _board.Find(test.id);
            Assert.AreEqual(new Vector2Int(6, 6), p.Approach);
            Assert.IsTrue(_board.TryRotate(p.Id, 1, out _));
            Assert.AreEqual(new RectInt(6, 3, 3, 2), p.Bounds);
            Assert.AreEqual(new Vector2Int(9, 4), p.Approach);
            Assert.IsNull(_board.At(new Vector2Int(6, 5)));
            Assert.AreSame(p, _board.At(new Vector2Int(8, 3)));
            for (int i = 0; i < 3; i++)
                Assert.IsTrue(_board.TryRotate(p.Id, 1, out _));
            Assert.AreEqual(new RectInt(6, 3, 2, 3), p.Bounds);
            Assert.AreEqual(new Vector2Int(6, 6), p.Approach);
            Assert.IsTrue(_board.TryRotate(p.Id, -1, out _));
            Assert.AreEqual(3, p.Turns);
        }

        [Test]
        public void RotationAndWrongSizeSwapRejectWithoutPartiallyMoving()
        {
            var p = _map.buildings.Single(v => v.id == "clinic");
            p.x = 3;
            p.z = 0;
            p.width = 2;
            p.depth = 3;
            p.movable = true;
            p.rotatable = true;
            _board = new DistrictBoard(_map);
            Plot clinic = _board.Find("clinic"), market = _board.Find(_map.market);
            RectInt before = clinic.Bounds, originalMarket = market.Bounds;
            Assert.IsFalse(_board.TryRotate(clinic.Id, 1, out _), "The wider rotated plot would occupy the main road.");
            Assert.IsFalse(_board.TrySwap(clinic.Id, market.Id, out _));
            Assert.AreEqual(0, clinic.Turns);
            Assert.AreEqual(before, clinic.Bounds);
            Assert.AreEqual(originalMarket, market.Bounds);
            foreach (Vector2Int c in before.allPositionsWithin)
                Assert.AreSame(clinic, _board.At(c));
        }

        [Test]
        public void FixedGarageCanTurnInPlaceButCannotMoveOrSwap()
        {
            Plot garage = _board.Find(_map.garage);
            Assert.IsFalse(_board.TryMove(garage.Id, new Vector2Int(6, 3), out _));
            Assert.IsTrue(_board.TryRotate(garage.Id, 1, out _));
            Assert.AreEqual(Vector2Int.right, garage.EntranceNormal);
            Assert.IsFalse(_board.TrySwap(_map.market, garage.Id, out _));
            Assert.AreSame(garage, _board.At(new Vector2Int(10, 5)));
        }

        [TestCase(2, 1, true)]
        [TestCase(2, 2, false)]
        [TestCase(1, 1, false)]
        [TestCase(0, 2, true)]
        public void AdjacencyRequiresAnEdge(int x, int z, bool shares)
        {
            Assert.AreEqual(shares, PlanReview.ShareEdge(new RectInt(0, 0, 2, 2), new RectInt(x, z, 1, 1)));
        }

        [Test]
        public void ApprovalUsesTheTileAheadAndAllVehicleEntrances()
        {
            _map.buildings.Single(p => p.id == "factory").movable = true;
            _board = new DistrictBoard(_map);
            Assert.IsTrue(_board.TryRotate(_map.warehouse, 1, out _));
            Assert.IsTrue(_board.TrySwap(_map.market, _map.exchangePlot, out _));
            var a = PlanReview.Surface(_board);
            Assert.AreEqual(3, a.Count);
            Assert.IsTrue(a.Approved);
            Assert.IsFalse(a.Drainage);
            Assert.AreEqual(_map.exchangePlot, _board.At(_map.drain.Cell).Id);
            Assert.IsTrue(_board.TryMove("factory", new Vector2Int(6, 3), out _), "Disconnected placement is legal.");
            a = PlanReview.Surface(_board);
            Assert.AreEqual(3, a.Count);
            Assert.IsFalse(a.VehicleAccess || a.Approved);
        }

        [TestCase("Clinic")]
        [TestCase("School")]
        [TestCase("Market")]
        public void DesignatedResidenceCanReceiveAnySpecifiedService(string use)
        {
            _map.buildings.Single(p => p.id == _map.exchangePlot).use = use;
            Assert.IsTrue(PlanReview.Surface(new DistrictBoard(_map)).Service);
        }

        [Test]
        public void SidebarRulesHaveIndependentPredicatesAndVehicleAccessIsAnExtraGate()
        {
            CollectionAssert.AreEquivalent(new[] { ApprovalCriterion.Transport, ApprovalCriterion.Housing,
                ApprovalCriterion.Drainage, ApprovalCriterion.ServiceCoverage }, PlanReview.Rules.Select(rule => rule.Criterion));
            foreach (var definition in _map.buildings.Where(p => p.use == "Housing" && p.id != _map.designatedHome))
                definition.use = "Reserved";
            _board = new DistrictBoard(_map);
            var none = PlanReview.Surface(_board);
            Assert.AreEqual(ApprovalCriterion.None, none.Passed);
            Assert.IsTrue(none.VehicleAccess);
            Assert.IsFalse(none.Approved);
            Assert.IsTrue(_board.TryRotate(_map.warehouse, 1, out _));
            Assert.AreEqual(ApprovalCriterion.Transport, PlanReview.Surface(_board).Passed);
            Assert.IsTrue(_board.TryMove(_map.market, new Vector2Int(6, 3), out _));
            Assert.AreEqual(ApprovalCriterion.Transport | ApprovalCriterion.Drainage, PlanReview.Surface(_board).Passed);
        }

        [Test]
        public void RotationRecognizesNewCriteriaEvenWhenTheTotalDoesNotChange()
        {
            // Turning a rectangular warehouse off the drain also disconnects it from the main road.
            var warehouse = _map.buildings.Single(p => p.id == _map.warehouse);
            warehouse.x = 6; warehouse.z = 3; warehouse.width = 3; warehouse.depth = 2;
            warehouse.entrance = "W"; warehouse.gateOffset = 0;
            _map.drain = new Site { x = 8, z = 3 };
            var session = new E0Session(_map);
            session.ViewedCriteria();
            session.FinishBriefing();
            session.ViewedEntrances();
            int before = session.Approval.Count;
            Assert.IsTrue(session.Approval.Transport);
            Assert.IsTrue(session.Rotate(_map.warehouse, 1, out string message));
            Assert.AreEqual(before, session.Approval.Count);
            Assert.AreEqual(ApprovalCriterion.Drainage, session.RotationAward);
            Assert.That(message, Does.Contain("Drainage"));
            Assert.AreEqual(TutorialStep.ExchangeMarket, session.Step);
        }

        [TestCase(-1)]
        [TestCase(1)]
        public void LosingTheEarnedRotationConditionRestoresTheLesson(int direction)
        {
            var s = new E0Session(_map);
            s.ViewedCriteria();
            s.FinishBriefing();
            Assert.AreEqual(TutorialStep.VehicleEntrances,s.Step);
            Assert.IsFalse(s.Rotate(_map.warehouse,out _));
            s.ViewedEntrances();
            Assert.IsTrue(s.Rotate(_map.warehouse, 1, out _));
            Assert.IsTrue(s.Rotate(_map.market, direction, out _));
            Assert.AreEqual(TutorialStep.ExchangeMarket, s.Step, "An unrelated turn keeps the earned condition.");
            Assert.IsTrue(s.Rotate(_map.garage, direction, out _));
            Assert.AreEqual(TutorialStep.ExchangeMarket, s.Step);
            Assert.IsTrue(s.Rotate(_map.warehouse, direction, out string lost));
            Assert.That(lost, Does.Contain("Transport"));
            Assert.AreEqual(ApprovalCriterion.None, s.RotationAward);
            Assert.AreEqual(TutorialStep.RotateWarehouse, s.Step);
            Assert.IsFalse(s.CanExchange(_map.market, _map.exchangePlot));
            Assert.IsFalse(s.Exchange(_map.market, _map.exchangePlot, out _));
            Assert.IsTrue(s.Rotate(_map.warehouse, -direction, out _));
            Assert.AreEqual(TutorialStep.ExchangeMarket, s.Step);
            Assert.IsTrue(s.Exchange(_map.market, _map.exchangePlot, out _));
            var swapped = s.Board.Find(_map.market).Bounds;
            Assert.IsTrue(s.Rotate(_map.warehouse, -direction, out _));
            Assert.AreEqual(TutorialStep.RotateWarehouse, s.Step);
            Assert.IsFalse(s.Submit(out _));
            Assert.IsTrue(s.Rotate(_map.warehouse, direction, out _));
            Assert.AreEqual(swapped, s.Board.Find(_map.market).Bounds);
            Assert.AreEqual(TutorialStep.Submit, s.Step);
            Assert.IsFalse(s.Submit(out _), "The rotated garage has lost its road access.");
            Assert.IsTrue(s.Rotate(_map.garage, -direction, out _));
            Assert.IsTrue(s.Submit(out _));
        }

        [Test]
        public void GarageOnCourtClearsTheDamageButBlocksDrainMaintenance()
        {
            _map.buildings.Single(p => p.id == _map.garage).movable = true;
            _map.buildings.Single(p => p.id == "market-court").movable = true;
            _board = new DistrictBoard(_map);
            Assert.IsTrue(_board.TryMove(_map.market, new Vector2Int(6, 3), out _));
            Assert.IsTrue(PlanReview.Surface(_board).Drainage);
            Assert.IsTrue(_board.TrySwap(_map.garage, "market-court", out _));
            Assert.IsNull(PlanReview.ExposedGarageCell(_board));
            Assert.IsTrue(PlanReview.Surface(_board).VehicleAccess);
            Assert.IsFalse(PlanReview.Surface(_board).Drainage);
            Assert.IsTrue(_board.TrySwap(_map.garage, "market-court", out _));
            Assert.IsTrue(PlanReview.Surface(_board).Drainage);
        }

        [Test]
        public void RiskNeedsDamagedWaterwayOverlapAndAnUnreinforcedGarage()
        {
            var garage = _map.buildings.Single(p => p.id == _map.garage);
            garage.reinforced = true;
            Assert.IsNull(PlanReview.ExposedGarageCell(new DistrictBoard(_map)));
            garage.reinforced = false;
            _map.damage = new[]
            {
                new Site
                {
                    x = 15,
                    z = 12
                }
            };
            Assert.IsNull(PlanReview.ExposedGarageCell(new DistrictBoard(_map)));
            garage.movable = true;
            _board = new DistrictBoard(_map);
            Assert.IsTrue(_board.TryMove(garage.id, new Vector2Int(6, 3), out _));
            Assert.IsNull(PlanReview.ExposedGarageCell(_board));
        }

        [Test]
        public void TrafficRunsOnConnectedStreetsAndTheSightlineCanDetectAnObstruction()
        {
            foreach (Site[] route in new[]
            {
                _map.throughRoute,
                _map.turningRoute
            }

            )
                for (int i = 1; i < route.Length; i++)
                {
                    Vector2Int c = route[i - 1].Cell, end = route[i].Cell, delta = end - c;
                    Assert.IsTrue(delta.x == 0 || delta.y == 0);
                    var step = new Vector2Int(System.Math.Sign(delta.x), System.Math.Sign(delta.y));
                    while (c != end)
                    {
                        Assert.AreNotEqual(Street.None, _board.StreetAt(c));
                        c += step;
                    }

                    Assert.AreNotEqual(Street.None, _board.StreetAt(c));
                }

            _map.buildings.Single(p => p.id == "clinic").movable = true;
            _board = new DistrictBoard(_map);
            Assert.IsTrue(_board.TryMove("clinic", new Vector2Int(6, 5), out _));
            Assert.IsFalse(PlanReview.SightlineClear(_board));
        }

        [Test]
        public void TutorialGatesActionsAndSubmissionDoesNotDiscloseRiskEarly()
        {
            var s = new E0Session(_map);
            Assert.IsFalse(s.ChangeLayer() || s.Submit(out _) || s.Exchange(_map.market, _map.exchangePlot, out _));
            Assert.AreEqual(TutorialStep.OpenCriteria, s.Step);
            Assert.IsFalse(s.Rotate(_map.warehouse, out _));
            s.ViewedCriteria();
            Assert.AreEqual(TutorialStep.ReadCriteria, s.Step);
            Assert.IsFalse(s.Rotate(_map.warehouse, out _));
            s.FinishBriefing();
            Assert.AreEqual(TutorialStep.VehicleEntrances,s.Step);
            Assert.IsFalse(s.Rotate(_map.warehouse,out _));
            s.ViewedEntrances();
            for (int i = 0; i < 4; i++) Assert.IsTrue(s.Rotate(_map.market, out _));
            Assert.AreEqual(TutorialStep.RotateWarehouse, s.Step, "Existing Housing approval cannot advance the rotation step.");
            Assert.IsTrue(s.Rotate(_map.warehouse, out string notice));
            Assert.That(notice, Does.Contain("Transport"));
            Assert.AreEqual(ApprovalCriterion.Transport, s.RotationAward);
            Assert.AreEqual(2, s.Approval.Count);
            Assert.IsFalse(s.Exchange(_map.market, _map.garage, out _));
            Assert.IsTrue(s.Exchange(_map.market, _map.exchangePlot, out _));
            Assert.AreEqual(3, s.Approval.Count);
            Assert.IsTrue(PlanReview.SightlineClear(s.Board));
            Assert.IsTrue(s.Rotate(_map.warehouse, -1, out _));
            Assert.IsFalse(s.Approval.Approved || s.Submit(out _));
            Assert.IsTrue(s.Rotate(_map.warehouse, 1, out _));
            Assert.IsTrue(s.Submit(out _));
            Assert.IsFalse(s.Rotate(_map.warehouse, out _));
            Assert.IsFalse(s.Submit(out _));
            Assert.IsNull(s.IncidentCell);
            Assert.IsFalse(s.ChangeLayer());
            s.Advance(E0Session.TrafficSeconds);
            Assert.AreEqual(TutorialStep.Incident, s.Step);
            Assert.IsFalse(s.Underground);
            Assert.IsFalse(s.ChangeLayer(), "Surface collapse owns the camera.");
            s.Advance(E0Session.RevealSeconds);
            Assert.IsTrue(s.Underground, "The film reveals the pipe automatically.");
            Assert.IsFalse(s.ChangeLayer());
            s.Advance(30f);
            Assert.AreEqual(TutorialStep.Review, s.Step);
            Assert.IsTrue(s.ChangeLayer());
            Assert.AreEqual(MapLayer.Separated, s.Layer);
            Assert.IsFalse(s.LayerLessonComplete);
            Assert.IsTrue(s.ChangeLayer());
            Assert.AreEqual(MapLayer.Outer, s.Layer);
            Assert.IsTrue(s.LayerLessonComplete);
            Assert.IsTrue(s.ChangeLayer());
            Assert.AreEqual(MapLayer.Inner, s.Layer);
        }
    }
}

using NUnit.Framework;
using UnityEngine;
using Mirrorhold.Planning;

namespace Mirrorhold.E0.Tests
{
    public class RewindAssessmentTests
    {
        private RewindPlan plan;
        [SetUp]
        public void OpenDistrict() => plan = new RewindPlan(E0Layout.Read(Resources.Load<TextAsset>("RewindDistrict")));
        private void Turn(string id, int direction, MapLayer layer = MapLayer.Outer) =>
            Assert.IsTrue(plan.Turn(id,direction,layer,out string reason),reason);
        private void Swap(string a, string b) => Assert.IsTrue(plan.Exchange(a,b,out string reason),reason);

        [Test]
        public void PublishedWalkthroughUsesTheActualCornersGatesAndWaterIntake()
        {
            Assert.AreEqual(RewindEnding.E1Collision,plan.Assessment.Ending);
            Assert.AreEqual(new Vector2Int(6,8),plan.Awning);
            Turn(plan.Map.market,1);
            Assert.AreEqual(new Vector2Int(6,10),plan.Awning);
            Assert.AreEqual(RewindEnding.E2Factory,plan.Assessment.Ending);
            Turn(plan.Sites.factory,-1);
            Assert.AreEqual(plan.Sites.westDock.Cell,plan.Board.Find(plan.Sites.factory).Approach);
            Swap(plan.Sites.workers,plan.Sites.garden);
            Assert.AreEqual(plan.Sites.schoolPath[0].Cell,plan.WorkerExit);
            Assert.AreEqual(plan.Sites.workers,plan.Board.At(plan.Map.drain.Cell).Id);
            Turn(RewindPlan.JunctionId,-1,MapLayer.Inner);
            var score = plan.Assessment;
            CollectionAssert.AreEqual(new[] {70,100,60,75},new[] {score.Traffic,score.Housing,score.Drainage,score.Service});
            Assert.AreEqual(RewindEnding.E4Safe,score.Ending);
            Swap(plan.Map.garage,plan.Sites.garageSite);
            Assert.IsTrue(plan.IntakeBlocked);
            Assert.IsFalse(plan.SupplySafe);
            Assert.AreNotEqual(RewindEnding.E4Safe,plan.Assessment.Ending);
        }

        [Test]
        public void EvacuationByTheAlleyAndMovingTheGaragePreserveTheInletAndOldSupply()
        {
            Turn(plan.Map.market,1);
            Turn(plan.Sites.factory,-1);
            Turn(plan.Sites.workers,1);
            Turn(plan.Sites.workers,1);
            Assert.IsTrue(plan.CouncilEscape);
            Swap(plan.Map.garage,plan.Sites.garageSite);
            Assert.IsFalse(plan.PipeLoaded);
            Assert.IsTrue(plan.OldSelected && plan.SupplySafe);
            Assert.AreEqual(RewindEnding.E4Safe,plan.Assessment.Ending);
            for (int i=0; i<40; i++) Turn(plan.Map.market,1);
            Assert.AreEqual(RewindEnding.E4Safe,plan.Assessment.Ending);
        }

        [Test]
        public void LocalSacrificeNeedsASignatureAndCanBeWithdrawnOrReturnedForRevision()
        {
            Assert.IsFalse(plan.Sign(out _));
            Swap(plan.Sites.reserve,plan.Sites.enclosure);
            Assert.AreEqual(RewindEnding.E1Collision,plan.Assessment.Ending);
            Assert.IsTrue(plan.Sign(out _));
            Assert.AreEqual(RewindEnding.E3Sacrifice,plan.Assessment.Ending);
            Turn(plan.Sites.factory,1);
            Assert.AreEqual(2,plan.Assessment.PassCount);
            Assert.AreEqual(RewindEnding.Rejected,plan.Assessment.Ending);
            Swap(plan.Sites.reserve,plan.Sites.enclosure);
            Assert.IsFalse(plan.Signed || plan.StoreInYard);
            Turn(plan.Sites.factory,-1);
            Assert.AreEqual(RewindEnding.E1Collision,plan.Assessment.Ending);
        }

        [Test]
        public void MarketWarehouseSwapChangesTheFreightRouteAndLayerInputIsScoped()
        {
            Assert.IsFalse(plan.Turn(RewindPlan.JunctionId,-1,MapLayer.Outer,out _));
            Assert.IsFalse(plan.Turn(plan.Map.market,1,MapLayer.Inner,out _));
            Assert.IsTrue(plan.Turn(plan.Map.market, 1, MapLayer.Separated, out _));
            Assert.IsFalse(plan.Assessment.BlindMeeting);
            Assert.IsTrue(plan.Turn(plan.Map.market, -1, MapLayer.Separated, out _));
            Assert.IsFalse(plan.Turn(RewindPlan.JunctionId, -1, MapLayer.Separated, out _));
            int initialDistance = plan.WarehouseRoute.Length;
            Swap(plan.Map.market,plan.Map.warehouse);
            Assert.IsTrue(plan.RouteChanged);
            Assert.Greater(plan.WarehouseRoute.Length,initialDistance);
            Assert.AreEqual(plan.Sites.crossing.Cell,plan.WarehouseRoute[plan.WarehouseRoute.Length-1]);
            foreach (var cell in plan.WarehouseRoute) Assert.AreNotEqual(Street.None,plan.Board.StreetAt(cell));
            Assert.IsFalse(plan.Assessment.BlindMeeting);
            Swap(plan.Map.market,plan.Map.warehouse);
            Assert.IsTrue(plan.Assessment.BlindMeeting);
        }

        [Test]
        public void LoadedOldMainHasItsOwnReachableEndingAndCanBeRepaired()
        {
            Turn(plan.Map.market, 1);
            Turn(plan.Sites.factory, -1);
            Turn(plan.Sites.workers, 1);
            Turn(plan.Sites.workers, 1);
            Assert.IsTrue(plan.PipeLoaded && plan.OldSelected && plan.CouncilEscape);
            Assert.GreaterOrEqual(plan.Assessment.PassCount, 3);
            Assert.AreEqual(RewindEnding.UndergroundEcho, plan.Assessment.Ending);
            Turn(RewindPlan.JunctionId, 1, MapLayer.Inner);
            Assert.AreEqual(RewindEnding.E2Factory, plan.Assessment.Ending, "A disconnected feed is a different failure.");
            Turn(RewindPlan.JunctionId, -1, MapLayer.Inner);
            Turn(RewindPlan.JunctionId, -1, MapLayer.Inner);
            Assert.AreEqual(RewindEnding.E4Safe, plan.Assessment.Ending);
        }

        [Test]
        public void CheckpointRejectsUnknownDuplicateOverlappingAndOffBoardPlots()
        {
            var map = E0Layout.Read(UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/E0/E0District.json"));
            var session = new E0Session(map);
            bool Accept(DistrictCheckpoint data) => E0Session.TryRestore(data, map, null, null, null, out _);
            Assert.IsTrue(Accept(session.Capture()));
            var data = session.Capture();
            data.plots[1].id = data.plots[0].id;
            Assert.IsFalse(Accept(data));
            data = session.Capture(); data.plots[0].turns = -1;
            Assert.IsFalse(Accept(data));
            data = session.Capture(); data.plots[0].x = int.MaxValue;
            Assert.IsFalse(Accept(data));
            data = session.Capture(); data.plots[0].id = "missing";
            Assert.IsFalse(Accept(data));
            data = session.Capture(); data.version = 47;
            Assert.IsFalse(Accept(data));
            data = session.Capture();
            var warehouse = System.Array.Find(data.plots, f => f.id == map.warehouse);
            var market = System.Array.Find(data.plots, f => f.id == map.market);
            warehouse.x = market.x; warehouse.z = market.z;
            Assert.IsFalse(Accept(data));
        }

        [Test]
        public void InterruptedOrCorruptNotebookFallsBackWithoutDestroyingTheLastGoodPage()
        {
            string directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "mirrorhold-store-" + System.Guid.NewGuid().ToString("N"));
            try
            {
                var store = new DistrictSaveStore(directory);
                Assert.IsFalse(store.TryRead(_ => true));
                Assert.IsTrue(store.Save(new DistrictCheckpoint { intro = true, passage = 1 }, out _));
                Assert.IsTrue(store.Save(new DistrictCheckpoint { intro = true, passage = 2 }, out _));
                System.IO.File.WriteAllText(System.IO.Path.Combine(directory, "notebook.json"), "{interrupted");
                Assert.IsTrue(store.TryRead(c => c.intro && c.passage == 1));
                Assert.IsTrue(store.Save(new DistrictCheckpoint { intro = true, passage = 3 }, out _));
                Assert.IsTrue(store.TryRead(c => c.passage == 3));
                Assert.IsTrue(store.TryRead(c => c.passage == 1));
            }
            finally { if (System.IO.Directory.Exists(directory)) System.IO.Directory.Delete(directory, true); }
        }

        [Test]
        public void ReviewPrecedesEveryEndingIncludingAuthorisedLoss()
        {
            foreach (bool signed in new[] { false, true })
            {
                var plan = new RewindAssessment(60, 100, 59, 59, true, true, true, true, signed);
                Assert.AreEqual(2, plan.PassCount);
                Assert.AreEqual(RewindEnding.Rejected, plan.Ending);
            }
        }

        [TestCase(true, false, false, false, true, RewindEnding.E3Sacrifice)]
        [TestCase(true, true, true, true, false, RewindEnding.E1Collision)]
        [TestCase(false, false, true, true, false, RewindEnding.E2Factory)]
        [TestCase(false, true, false, true, false, RewindEnding.E2Factory)]
        [TestCase(false, true, true, false, false, RewindEnding.E2Factory)]
        [TestCase(false, true, true, true, false, RewindEnding.E4Safe)]
        public void OnlyTheSubmittedConditionsDecideTheEnding(bool blind, bool west, bool escape,
            bool water, bool signed, RewindEnding expected)
        {
            var plan = new RewindAssessment(70, 100, 60, 45, blind, west, escape, water, signed);
            Assert.AreEqual(3, plan.PassCount);
            Assert.AreEqual(expected, plan.Ending);
        }
    }
}

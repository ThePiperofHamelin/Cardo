using System;
using System.Collections.Generic;
using Mirrorhold.Planning;
using UnityEngine;

namespace Mirrorhold.E0
{
    [Serializable]
    public sealed class RewindSites
    {
        public string workers, factory, garden, garageSite, reserve, enclosure;
        public Site crossing, blindCorner, marketAwning, westDock;
        public Site[] schoolPath, alley;
        public int trafficBase, gateScore, sightScore, alternateRouteScore;
        public int housingBase, gardenHousingScore, exitScore;
        public int drainBase, clearInletScore, workingSupplyScore;
        public int serviceBase, marketCoverageScore;
    }

    // The logical board owns all positions. Assessment, drawings and the transfer form read those positions.
    public sealed class RewindPlan
    {
        public const string JunctionId = "water-junction";
        public DistrictBoard Board { get; }
        public E0Layout Map => Board.Layout;
        public RewindSites Sites => Map.rewind;
        public int ValveTurns { get; private set; }
        public bool Signed { get; private set; }
        public Vector2Int JunctionCell => Map.bypass[0].Cell;
        private readonly Dictionary<string, string> partners = new Dictionary<string, string>();
        private readonly bool oldRouteConnected, bypassRouteConnected;
        private readonly int scheduledDifference;
        public Vector2Int[] WarehouseRoute { get; private set; }
        public Vector2Int[] FactoryRoute { get; private set; }
        public int FreightRevision { get; private set; }

        public RewindPlan(E0Layout map)
        {
            if (map.rewind == null) throw new ArgumentException("The district has no rewind sites.");
            Board = new DistrictBoard(map);
            Pair(map.market, map.warehouse);
            Pair(Sites.workers, Sites.garden);
            Pair(map.garage, Sites.garageSite);
            Pair(Sites.reserve, Sites.enclosure);
            TraceFreight();
            if (WarehouseRoute.Length < 2 || FactoryRoute.Length < 2)
                throw new ArgumentException("Both initial loading gates must reach the freight crossing.");
            // Dispatch is synchronized at F7 for the authored opening routes. Moving a gate changes the arrival time.
            scheduledDifference = FactoryRoute.Length - WarehouseRoute.Length;
            var pump = map.collector[map.collector.Length - 1].Cell;
            var junctionIndex = Array.FindIndex(map.oldChannel, node => node.Cell == JunctionCell);
            oldRouteConnected = junctionIndex > 0 && map.oldChannel[map.oldChannel.Length - 1].Cell == pump;
            bypassRouteConnected = junctionIndex > 0 && map.bypass[map.bypass.Length - 1].Cell == pump &&
                OnRoute(map.bypassAccess.Cell, map.bypass);
        }

        private void TraceFreight()
        {
            WarehouseRoute = StreetRoute(Board.Find(Map.warehouse).Approach);
            FactoryRoute = StreetRoute(Board.Find(Sites.factory).Approach);
            FreightRevision++;
        }

        private Vector2Int[] StreetRoute(Vector2Int gate)
        {
            var end = Sites.crossing.Cell;
            if (Board.StreetAt(gate) == Street.None) return Array.Empty<Vector2Int>();
            var previous = new Dictionary<Vector2Int,Vector2Int> { [gate] = gate };
            var queue = new Queue<Vector2Int>();
            queue.Enqueue(gate);
            var directions = new[] { Vector2Int.up, Vector2Int.left, Vector2Int.down, Vector2Int.right };
            while (queue.Count > 0)
            {
                var at = queue.Dequeue();
                if (at == end)
                {
                    var path = new List<Vector2Int> { at };
                    while (at != gate) { at = previous[at]; path.Add(at); }
                    path.Reverse();
                    return path.ToArray();
                }
                foreach (var direction in directions)
                {
                    var next = at + direction;
                    if (Board.StreetAt(next) == Street.None || previous.ContainsKey(next)) continue;
                    previous.Add(next,at);
                    queue.Enqueue(next);
                }
            }
            return Array.Empty<Vector2Int>();
        }

        private void Pair(string a, string b)
        {
            Board.Find(a);
            Board.Find(b);
            partners.Add(a, b);
            partners.Add(b, a);
        }

        public string Partner(string id) => id != null && partners.TryGetValue(id, out var other) ? other : null;
        public string NameOf(string id) => id == JunctionId ? "L9  /  Water junction" : Board.Find(id).Definition.label;
        public Vector2Int InitialSite(string id)
        {
            var d = Board.Find(id).Definition;
            return new Vector2Int(d.x, d.z);
        }

        public string PlacementHint(string id)
        {
            string partner = Partner(id);
            if (partner != null) return $"Exchange {NameOf(id)} with {NameOf(partner)}.";
            return Board.Find(id).Definition.rotatable ? "This parcel can turn in place." : "This parcel is fixed in this survey.";
        }

        public bool CanExchange(string a, string b) => a != null && b != null && Partner(a) == b && Board.CanSwap(a,b,out _);
        public bool Exchange(string a, string b, out string message)
        {
            if (b == null || Partner(a) != b)
            {
                message = Board.TryFind(a, out _) ? PlacementHint(a) : "Select a parcel to exchange.";
                return false;
            }
            if (!Board.TrySwap(a, b, out message)) return false;
            if (a == Map.warehouse || b == Map.warehouse) TraceFreight();
            if (Signed && !StoreInYard)
            {
                Signed = false;
                message = "The store is back at home. Its transfer has been cancelled.";
            }
            else message = StoreInYard && !Signed ? "Reserve store inside the walled yard. Sign the transfer to authorise local loss." :
                NameOf(a) + " and " + NameOf(b) + " exchanged.";
            return true;
        }

        public bool Turn(string id, int direction, MapLayer layer, out string message)
        {
            if (direction != -1 && direction != 1)
            {
                message = "Turn one quarter at a time.";
                return false;
            }
            if (layer == MapLayer.Inner && id == JunctionId)
            {
                ValveTurns = GridRotation.Normalize(ValveTurns + direction);
                message = WaterReading;
                return true;
            }
            if (!MapLayerView.ShowsSurface(layer) || !Board.TryFind(id, out var plot) || !plot.Definition.rotatable)
            {
                message = layer == MapLayer.Inner ? "Select the L9 junction to turn it." : "Select a turnable parcel on the surface.";
                return false;
            }
            if (!Board.TryRotate(id, direction, out message)) return false;
            if (id == Map.warehouse || id == Sites.factory) TraceFreight();
            message = NameOf(id) + " turned.";
            return true;
        }

        internal bool RestoreOperations(int valve, bool signed)
        {
            if (valve < 0 || valve > 3 || (signed && !StoreInYard)) return false;
            ValveTurns = valve;
            Signed = signed;
            TraceFreight();
            return true;
        }

        public bool StoreInYard => Board.Find(Sites.reserve).Origin == InitialSite(Sites.enclosure);
        public bool Sign(out string message)
        {
            if (!StoreInYard || Signed)
            {
                message = "Move the reserve store into the walled yard before signing.";
                return false;
            }
            Signed = true;
            message = "Transfer signed. Move the store home before submitting to withdraw it.";
            return true;
        }

        private static bool OnRoute(Vector2Int c, Site[] route)
        {
            for (int i = 1; i < route.Length; i++)
            {
                var a = route[i - 1].Cell;
                var b = route[i].Cell;
                if (a.x == b.x && c.x == a.x && c.y >= Math.Min(a.y, b.y) && c.y <= Math.Max(a.y, b.y) ||
                    a.y == b.y && c.y == a.y && c.x >= Math.Min(a.x, b.x) && c.x <= Math.Max(a.x, b.x)) return true;
            }
            return false;
        }

        public Vector2Int Awning
        {
            get
            {
                var plot = Board.Find(Map.market);
                return plot.Origin + GridRotation.Cell(Sites.marketAwning.Cell,
                    new Vector2Int(plot.Definition.width, plot.Definition.depth), plot.Turns);
            }
        }

        public bool OldSelected => ValveTurns == 0;
        public bool BypassSelected => ValveTurns == 3;
        public bool IntakeBlocked => Board.Find(Map.garage).Bounds.Contains(Map.bypassAccess.Cell);
        public bool PipeLoaded => PlanReview.ExposedGarageCell(Board).HasValue;
        public bool SupplySafe => OldSelected && oldRouteConnected && !PipeLoaded ||
            BypassSelected && bypassRouteConnected && !IntakeBlocked;

        public string WaterReading => OldSelected ? (PipeLoaded ? "Old main active. The garage loads the damaged reach." :
                "Old main active. The damaged reach is clear of the garage.") :
            BypassSelected ? (IntakeBlocked ? "No supply. The garage covers the bypass intake at M5." :
                "Bypass active. Water clears the damaged reach and reaches the pump.") :
            "No supply. The L9 outlet does not meet a feed.";

        public Vector2Int WorkerExit
        {
            get
            {
                var home = Board.Find(Sites.workers);
                var size = new Vector2Int(home.Definition.width, home.Definition.depth);
                var gate = GridRotation.Cell(new Vector2Int(size.x-1, 0), size, home.Turns);
                return home.Origin + gate + GridRotation.Direction(Vector2Int.right, home.Turns);
            }
        }
        public bool SchoolEscape => WorkerExit == Sites.schoolPath[0].Cell;
        public bool CouncilEscape => WorkerExit == Sites.alley[0].Cell;
        public bool RouteChanged => Board.Find(Map.warehouse).Origin == InitialSite(Map.market);

        public RewindAssessment Assessment
        {
            get
            {
                var factory = Board.Find(Sites.factory);
                var market = Board.Find(Map.market);
                var warehouse = Board.Find(Map.warehouse);
                bool blind = Awning == Sites.blindCorner.Cell;
                bool west = factory.Approach == Sites.westDock.Cell && Board.StreetAt(factory.Approach) != Street.None;
                bool escape = SchoolEscape || CouncilEscape;
                bool garden = Board.Find(Sites.workers).Origin == InitialSite(Sites.garden);
                bool inletClear = Board.At(Map.drain.Cell)?.Id != Sites.workers;
                var homes = Board.Find(Map.designatedHome).Bounds;
                var m = market.Bounds;
                int streetGap = Math.Max(0, Math.Max(homes.xMin - m.xMax, m.xMin - homes.xMax)) +
                    Math.Max(0, Math.Max(homes.yMin - m.yMax, m.yMin - homes.yMax));
                int gates = (Board.StreetAt(factory.Approach) != Street.None ? 1 : 0) +
                    (Board.StreetAt(warehouse.Approach) != Street.None ? 1 : 0);
                int traffic = Sites.trafficBase + gates * Sites.gateScore + (!blind ? Sites.sightScore : 0) +
                    (RouteChanged ? Sites.alternateRouteScore : 0);
                int housing = Sites.housingBase + (garden ? Sites.gardenHousingScore : 0) + (escape ? Sites.exitScore : 0);
                int drainage = Sites.drainBase + (inletClear ? Sites.clearInletScore : 0) + (SupplySafe ? Sites.workingSupplyScore : 0);
                int service = Sites.serviceBase + (streetGap <= 1 ? Sites.marketCoverageScore : 0);
                bool simultaneous = WarehouseRoute.Length > 0 && FactoryRoute.Length > 0 &&
                    FactoryRoute.Length - WarehouseRoute.Length == scheduledDifference;
                return new RewindAssessment(traffic,housing,drainage,service,blind && simultaneous,west,escape,SupplySafe,Signed && StoreInYard,OldSelected && PipeLoaded);
            }
        }

        public string TransferNote => !StoreInYard ? null : Signed ?
            "Reserve store transfer signed. Return it to cancel." : "Reserve store in the yard. Its transfer still needs a signature.";
        public string Note(int index)
        {
            switch (index)
            {
                case 0: return "Gold traces the warehouse truck. Blue traces the factory truck. Inspect the market awning at G6. Turn the market or exchange its parcel with the warehouse. " +
                    (Assessment.BlindMeeting ? "The meeting is still blind." : "The blind meeting is cleared.");
                case 1: return "The factory needs the west loading yard. Move worker housing to the garden by the school path, or turn the exit towards the council alley. " +
                    (SchoolEscape ? "The school path is connected." : CouncilEscape ? "The council alley is connected." : "The exit faces the freight lane or a closed edge.");
                case 2: return "Trace K7–K9 under the garage. Move the garage or turn L9 counterclockwise. The spare garage site covers M5. " + WaterReading;
                default: return "The council may give up the reserve store. Move it to the walled yard and sign. Returning it cancels consent. The same three approvals are required.";
            }
        }
    }
}

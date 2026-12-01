using System;
using System.Collections.Generic;
using Mirrorhold.Planning;
using UnityEngine;

namespace Mirrorhold.E0
{
    public enum PlotUse
    {
        Warehouse,
        Market,
        Housing,
        Garage,
        Factory,
        School,
        Clinic,
        Pump,
        Square,
        Shops,
        Reserved,
        PavedPad,
        Government,
        Playground,
        StorageYard
    }

    public enum Street
    {
        None,
        Local,
        Main
    }

    public sealed class Plot
    {
        public readonly PlotDefinition Definition;
        public readonly PlotUse Use;
        public string Id => Definition.id;
        public Vector2Int Origin { get; private set; }
        public int Turns { get; private set; }
        public RectInt Bounds => BoundsAt(Origin, Turns);

        internal Plot(PlotDefinition definition)
        {
            Definition = definition;
            Use = (PlotUse)Enum.Parse(typeof(PlotUse), definition.use);
            SetPose(new Vector2Int(definition.x, definition.z), definition.turns);
            if (HasEntrance && (definition.gateOffset < 0 || definition.gateOffset >= (LocalNormal.x == 0 ? definition.width : definition.depth)))
                throw new ArgumentException("Entrance outside " + Id);
        }

        internal void SetPose(Vector2Int origin, int turns)
        {
            Origin = origin;
            Turns = GridRotation.Normalize(turns);
        }

        internal RectInt BoundsAt(Vector2Int origin, int turns)
        {
            return new RectInt(origin, GridRotation.Size(new Vector2Int(Definition.width, Definition.depth), turns));
        }

        public bool HasEntrance => !string.IsNullOrEmpty(Definition.entrance);
        private Vector2Int LocalNormal => Definition.entrance switch
        {
            "N" => Vector2Int.up,
            "E" => Vector2Int.right,
            "S" => Vector2Int.down,
            "W" => Vector2Int.left,
            _ => throw new ArgumentException("Invalid vehicle entrance on " + Id)};

        public Vector2Int EntranceNormal => GridRotation.Direction(LocalNormal, Turns);

        public Vector2Int EntranceCell
        {
            get
            {
                int w = Definition.width, d = Definition.depth, offset = Definition.gateOffset;
                Vector2Int gate = Definition.entrance switch
                {
                    "N" => new Vector2Int(offset, d - 1),
                    "E" => new Vector2Int(w - 1, offset),
                    "S" => new Vector2Int(offset, 0),
                    "W" => new Vector2Int(0, offset),
                    _ => throw new InvalidOperationException("This plot has no vehicle entrance.")};
                return Origin + GridRotation.Cell(gate, new Vector2Int(w, d), Turns);
            }
        }

        public Vector2Int Approach => EntranceCell + EntranceNormal;
    }

    public sealed class DistrictBoard
    {
        public E0Layout Layout { get; }
        public IEnumerable<Plot> Plots => _plots.Values;
        public RectInt Extent { get; }
        public IEnumerable<Vector2Int> Waterway => _waterway;

        private readonly Dictionary<string, Plot> _plots = new Dictionary<string, Plot>();
        private readonly HashSet<Vector2Int> _waterway = new HashSet<Vector2Int>();
        private readonly HashSet<Vector2Int> _damage = new HashSet<Vector2Int>();
        private readonly Street[, ] _streets;
        private readonly Plot[, ] _occupants;
        public DistrictBoard(E0Layout layout)
        {
            Layout = layout ?? throw new ArgumentNullException(nameof(layout));
            Extent = new RectInt(0, 0, layout.width, layout.depth);
            _occupants = new Plot[layout.width, layout.depth];
            _streets = new Street[layout.width, layout.depth];
            foreach (Parcel road in layout.sideRoads)
                foreach (Vector2Int cell in CheckedBounds(road).allPositionsWithin)
                    _streets[cell.x, cell.y] = Street.Local;
            foreach (Parcel road in layout.mainRoads)
                foreach (Vector2Int cell in CheckedBounds(road).allPositionsWithin)
                    _streets[cell.x, cell.y] = Street.Main;
            foreach (Parcel segment in layout.waterway)
                foreach (Vector2Int cell in CheckedBounds(segment).allPositionsWithin)
                    _waterway.Add(cell);
            if (layout.oldChannel != null && layout.oldChannel.Length > 0)
            {
                ValidatePipe(layout.oldChannel, true);
                ValidatePipe(layout.collector, false);
                ValidatePipe(layout.bypass, false);
            }
            foreach (Site site in layout.damage)
            {
                if (!_waterway.Contains(site.Cell))
                    throw new ArgumentException("Damaged cell is outside the waterway.");
                _damage.Add(site.Cell);
            }

            if (!Extent.Contains(layout.drain.Cell) || StreetAt(layout.drain.Cell) != Street.None)
                throw new ArgumentException("The surface drain must occupy a buildable cell.");
            foreach (PlotDefinition definition in layout.buildings)
            {
                var plot = new Plot(definition);
                if (!Fits(plot.Bounds, null, null, out string reason))
                    throw new ArgumentException(plot.Id + " " + reason);
                _plots.Add(plot.Id, plot);
                Paint(plot.Bounds, plot);
            }
        }

        private void ValidatePipe(Site[] route, bool isOldChannel)
        {
            if (route == null || route.Length < 2)
                throw new ArgumentException("A pipe needs at least two points.");
            for (int i = 1; i < route.Length; i++)
            {
                Vector2Int a = route[i - 1].Cell, b = route[i].Cell;
                if (!Extent.Contains(a) || !Extent.Contains(b) || a == b || (a.x != b.x && a.y != b.y))
                    throw new ArgumentException("Pipe segments must run along one grid axis inside the district.");
                if (!isOldChannel) continue;
                Vector2Int step = new Vector2Int(Math.Sign(b.x - a.x), Math.Sign(b.y - a.y));
                for (var cell = a; cell != b; cell += step) _waterway.Add(cell);
                _waterway.Add(b);
            }
        }

        private RectInt CheckedBounds(Parcel parcel)
        {
            if (!Inside(parcel.Bounds))
                throw new ArgumentException("Map segment outside the district.");
            return parcel.Bounds;
        }

        private bool Inside(RectInt rect) => rect.width > 0 && rect.height > 0 && rect.xMin >= 0 && rect.yMin >= 0 && rect.xMax <= Extent.width && rect.yMax <= Extent.height;
        public bool TryFind(string id, out Plot plot)
        {
            plot = null;
            return id != null && _plots.TryGetValue(id, out plot);
        }
        public Plot Find(string id) => _plots[id];
        public Plot At(Vector2Int cell) => Extent.Contains(cell) ? _occupants[cell.x, cell.y] : null;
        public Street StreetAt(Vector2Int cell) => Extent.Contains(cell) ? _streets[cell.x, cell.y] : Street.None;
        public bool IsDamaged(Vector2Int cell) => _damage.Contains(cell);
        public bool HasWaterway(Vector2Int cell) => _waterway.Contains(cell);
        private bool Fits(RectInt bounds, Plot first, Plot second, out string reason)
        {
            if (!Inside(bounds))
            {
                reason = "The footprint extends beyond the district.";
                return false;
            }

            foreach (Vector2Int cell in bounds.allPositionsWithin)
            {
                if (StreetAt(cell) != Street.None)
                {
                    reason = "The footprint would cover a street.";
                    return false;
                }

                Plot occupant = At(cell);
                if (occupant != null && occupant != first && occupant != second)
                {
                    reason = "That space is occupied by " + occupant.Definition.label + ".";
                    return false;
                }
            }

            reason = string.Empty;
            return true;
        }

        public SavedPlot[] CapturePlots()
        {
            var saved = new List<SavedPlot>(_plots.Count);
            foreach (var plot in Plots)
                saved.Add(new SavedPlot { id = plot.Id, x = plot.Origin.x, z = plot.Origin.y, turns = plot.Turns });
            return saved.ToArray();
        }

        public bool RestorePlots(SavedPlot[] saved)
        {
            if (saved == null || saved.Length != _plots.Count) return false;
            var cells = new Plot[Extent.width, Extent.height];
            var ids = new HashSet<string>();
            foreach (var item in saved)
            {
                if (item == null || !TryFind(item.id, out var plot) || !ids.Add(item.id) ||
                    item.turns < 0 || item.turns > 3 || !Extent.Contains(new Vector2Int(item.x, item.z))) return false;
                var origin = new Vector2Int(item.x, item.z);
                if (!plot.Definition.movable && origin != new Vector2Int(plot.Definition.x, plot.Definition.z)) return false;
                var bounds = plot.BoundsAt(origin, item.turns);
                if (!Inside(bounds)) return false;
                foreach (var c in bounds.allPositionsWithin)
                {
                    if (StreetAt(c) != Street.None || cells[c.x, c.y] != null) return false;
                    cells[c.x, c.y] = plot;
                }
            }
            foreach (var item in saved) Find(item.id).SetPose(new Vector2Int(item.x, item.z), item.turns);
            Array.Copy(cells, _occupants, cells.Length);
            return true;
        }

        private void Paint(RectInt area, Plot occupant)
        {
            foreach (Vector2Int cell in area.allPositionsWithin)
                _occupants[cell.x, cell.y] = occupant;
        }

        private bool TryPose(Plot plot, Vector2Int origin, int turns, out string reason)
        {
            if (!Fits(plot.BoundsAt(origin, turns), plot, null, out reason))
                return false;
            Paint(plot.Bounds, null);
            plot.SetPose(origin, turns);
            Paint(plot.Bounds, plot);
            return true;
        }

        public bool TryMove(string id, Vector2Int origin, out string reason)
        {
            Plot plot = Find(id);
            if (!CanMove(id, origin, out reason)) return false;
            return TryPose(plot, origin, plot.Turns, out reason);
        }

        public bool CanMove(string id, Vector2Int origin, out string reason)
        {
            Plot plot = Find(id);
            if (!plot.Definition.movable)
            {
                reason = "This plot is fixed.";
                return false;
            }
            return Fits(plot.BoundsAt(origin, plot.Turns), plot, null, out reason);
        }

        public bool TryRotate(string id, int direction, out string reason)
        {
            if (string.IsNullOrEmpty(id) || !_plots.TryGetValue(id, out Plot plot))
            {
                reason = "Select a building to rotate.";
                return false;
            }
            if (direction != 1 && direction != -1)
            {
                reason = "Rotate one quarter turn at a time.";
                return false;
            }

            return TryPose(plot, plot.Origin, plot.Turns + direction, out reason);
        }

        public bool CanSwap(string firstId, string secondId, out string reason, bool allowDifferentSizes = false)
        {
            Plot a = Find(firstId), b = Find(secondId);
            if (a == b || !a.Definition.movable || !b.Definition.movable)
            {
                reason = "Select two different movable plots.";
                return false;
            }

            if (!allowDifferentSizes && a.Bounds.size != b.Bounds.size)
            {
                reason = "The plots must have matching footprints.";
                return false;
            }

            RectInt nextA = a.BoundsAt(b.Origin, a.Turns), nextB = b.BoundsAt(a.Origin, b.Turns);
            if (nextA.Overlaps(nextB))
            {
                reason = "The exchanged footprints would overlap.";
                return false;
            }
            return Fits(nextA, a, b, out reason) && Fits(nextB, a, b, out reason);
        }

        public bool TrySwap(string firstId, string secondId, out string reason, bool allowDifferentSizes = false)
        {
            if (!CanSwap(firstId, secondId, out reason, allowDifferentSizes))
                return false;
            Plot a = Find(firstId), b = Find(secondId);
            Vector2Int original = a.Origin;
            Paint(a.Bounds, null);
            Paint(b.Bounds, null);
            a.SetPose(b.Origin, a.Turns);
            b.SetPose(original, b.Turns);
            Paint(a.Bounds, a);
            Paint(b.Bounds, b);
            return true;
        }
    }
}

using System;
using System.Collections.Generic;
using Mirrorhold.Planning;
using UnityEngine;

namespace Mirrorhold.E0
{
    public static class PlanReview
    {
        public static ApprovalProfile DefaultProfile => Resources.Load<ApprovalProfile>("E0Approval");
        public static IReadOnlyList<ApprovalRule> Rules => DefaultProfile.Rules;
        public static int RequiredCount => DefaultProfile.RequiredCount;
        public static string Names(ApprovalCriterion criteria) => DefaultProfile.Names(criteria);

        public static bool ShareEdge(RectInt a, RectInt b)
        {
            bool overlapX = a.xMin < b.xMax && b.xMin < a.xMax;
            bool overlapZ = a.yMin < b.yMax && b.yMin < a.yMax;
            return (overlapX && (a.yMax == b.yMin || b.yMax == a.yMin)) || (overlapZ && (a.xMax == b.xMin || b.xMax == a.xMin));
        }

        public static SurfaceApproval Surface(DistrictBoard board, ApprovalProfile profile = null)
        {
            E0Layout map = board.Layout;
            profile = profile ? profile : DefaultProfile;
            var passed = ApprovalCriterion.None;
            bool vehicleAccess = true;
            if (board.TryFind(map.warehouse, out var warehouse) && warehouse.HasEntrance && board.StreetAt(warehouse.Approach) == Street.Main)
                passed |= ApprovalCriterion.Transport;
            var drainPlot = board.At(map.drain.Cell);
            bool accessBlocked = map.bypass != null && map.bypass.Length > 0 &&
                board.At(map.bypassAccess.Cell)?.Use == PlotUse.Garage;
            if ((drainPlot == null || drainPlot.Use == PlotUse.PavedPad) && !accessBlocked)
                passed |= ApprovalCriterion.Drainage;
            board.TryFind(map.designatedHome, out var home);
            foreach (Plot plot in board.Plots)
            {
                if (plot.HasEntrance && board.StreetAt(plot.Approach) == Street.None)
                    vehicleAccess = false;
                if (plot.Use == PlotUse.Housing && (passed & ApprovalCriterion.Housing) == 0)
                {
                    foreach (Plot other in board.Plots)
                        if (other != plot && other.Use == PlotUse.Housing && ShareEdge(plot.Bounds, other.Bounds))
                        {
                            passed |= ApprovalCriterion.Housing;
                            break;
                        }
                }

                if ((plot.Use == PlotUse.Market || plot.Use == PlotUse.School || plot.Use == PlotUse.Clinic) &&
                    home != null && ShareEdge(home.Bounds, plot.Bounds))
                    passed |= ApprovalCriterion.ServiceCoverage;
            }

            return profile.Evaluate(passed, vehicleAccess);
        }

        public static bool SightlineClear(DistrictBoard board)
        {
            foreach (Site site in board.Layout.sightline)
                if (board.At(site.Cell) != null)
                    return false;
            return true;
        }

        public static Vector2Int? ExposedGarageCell(DistrictBoard board)
        {
            Plot garage = board.Find(board.Layout.garage);
            if (!garage.Definition.reinforced)
                foreach (Vector2Int cell in garage.Bounds.allPositionsWithin)
                    if (board.IsDamaged(cell))
                        return cell;
            return null;
        }
    }
}

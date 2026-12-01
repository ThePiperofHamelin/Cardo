using Mirrorhold.Planning;

namespace Mirrorhold.E0
{
    public enum RewindEnding { Rejected, E1Collision, E2Factory, E3Sacrifice, E4Safe, UndergroundEcho }

    // Immutable evidence captured at submission. Replays cannot change the recorded outcome.
    public readonly struct RewindAssessment
    {
        public const int PassMark = 60;
        public readonly int Traffic, Housing, Drainage, Service;
        public readonly bool BlindMeeting, WestDock, EscapeRoute, WaterSupply, SignedYard, LoadedOldMain;
        public ApprovalCriterion Marks =>
            (Traffic >= PassMark ? ApprovalCriterion.Transport : 0) |
            (Housing >= PassMark ? ApprovalCriterion.Housing : 0) |
            (Drainage >= PassMark ? ApprovalCriterion.Drainage : 0) |
            (Service >= PassMark ? ApprovalCriterion.ServiceCoverage : 0);
        public int PassCount => (Traffic >= PassMark ? 1 : 0) + (Housing >= PassMark ? 1 : 0) +
                                (Drainage >= PassMark ? 1 : 0) + (Service >= PassMark ? 1 : 0);

        public RewindAssessment(int traffic, int housing, int drainage, int service, bool blindMeeting,
            bool westDock, bool escapeRoute, bool waterSupply, bool signedYard, bool loadedOldMain = false)
        {
            Traffic = traffic;
            Housing = housing;
            Drainage = drainage;
            Service = service;
            BlindMeeting = blindMeeting;
            WestDock = westDock;
            EscapeRoute = escapeRoute;
            WaterSupply = waterSupply;
            SignedYard = signedYard;
            LoadedOldMain = loadedOldMain;
        }

        public RewindEnding Ending
        {
            get
            {
                if (PassCount < 3) return RewindEnding.Rejected;
                if (SignedYard) return RewindEnding.E3Sacrifice;
                if (BlindMeeting) return RewindEnding.E1Collision;
                if (WestDock && EscapeRoute && LoadedOldMain && !WaterSupply) return RewindEnding.UndergroundEcho;
                if (!WestDock || !EscapeRoute || !WaterSupply) return RewindEnding.E2Factory;
                return RewindEnding.E4Safe;
            }
        }
    }
}

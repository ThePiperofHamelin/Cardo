using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Mirrorhold.Planning
{
    [Flags]
    public enum ApprovalCriterion { None = 0, Transport = 1, Housing = 2, Drainage = 4, ServiceCoverage = 8 }

    [Serializable]
    public sealed class ApprovalRule
    {
        public ApprovalCriterion Criterion;
        public string Title;
        [TextArea] public string Explanation;
    }

    public readonly struct SurfaceApproval
    {
        public readonly ApprovalCriterion Passed;
        public readonly int Count;
        public readonly bool VehicleAccess, Approved;
        internal SurfaceApproval(ApprovalCriterion passed, int count, bool access, bool approved)
        {
            Passed = passed;
            Count = count;
            VehicleAccess = access;
            Approved = approved;
        }

        public bool Meets(ApprovalCriterion criterion) => criterion != ApprovalCriterion.None && (Passed & criterion) == criterion;
        public bool Transport => Meets(ApprovalCriterion.Transport);
        public bool Housing => Meets(ApprovalCriterion.Housing);
        public bool Drainage => Meets(ApprovalCriterion.Drainage);
        public bool Service => Meets(ApprovalCriterion.ServiceCoverage);
    }

    [CreateAssetMenu(menuName = "Mirrorhold/Approval Profile")]
    public sealed class ApprovalProfile : ScriptableObject
    {
        [SerializeField] private ApprovalRule[] rules = Array.Empty<ApprovalRule>();
        [SerializeField, Min(0)] private int requiredCount;
        [SerializeField] private bool requireVehicleAccess;
        public IReadOnlyList<ApprovalRule> Rules => rules;
        public int RequiredCount => requiredCount;
        public bool RequireVehicleAccess => requireVehicleAccess;
        public string Names(ApprovalCriterion mask) =>
            string.Join(", ", rules.Where(rule => (rule.Criterion & mask) != 0).Select(rule => rule.Title));

        public void Validate()
        {
            if (requiredCount < 0 || requiredCount > rules.Length)
                throw new InvalidOperationException(name + ": the required count must fit the list of rules.");
            var seen = ApprovalCriterion.None;
            foreach (var rule in rules)
            {
                if (rule == null || rule.Criterion == ApprovalCriterion.None || !Enum.IsDefined(typeof(ApprovalCriterion), rule.Criterion)
                    || (seen & rule.Criterion) != 0 || string.IsNullOrWhiteSpace(rule.Title))
                    throw new InvalidOperationException(name + ": each row needs a distinct criterion and a title.");
                seen |= rule.Criterion;
            }
        }

        public SurfaceApproval Evaluate(ApprovalCriterion satisfied, bool vehicleAccess)
        {
            var passed = ApprovalCriterion.None;
            int count = 0;
            foreach (var rule in rules)
            {
                if ((satisfied & rule.Criterion) == 0) continue;
                passed |= rule.Criterion;
                count++;
            }
            return new SurfaceApproval(passed, count, vehicleAccess, count >= requiredCount && (!requireVehicleAccess || vehicleAccess));
        }
    }
}

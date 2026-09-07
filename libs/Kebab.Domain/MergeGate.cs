namespace Kebab.Domain;

public sealed record MergePolicy(uint MinApprovals, bool BlockOnChangesRequested)
{
    public static MergePolicy ClioDefault { get; } = new(1, true);
}

public sealed record MergeReadiness(
    IReadOnlyList<string> Approvals,
    IReadOnlyList<string> ChangesRequested,
    uint ApprovalsRemaining,
    IReadOnlyList<string> UnmetReasons)
{
    public bool OverrideRequired => UnmetReasons.Count > 0;

    public bool IsMergeable() => !OverrideRequired;
}

public static class MergeGate
{
    public static MergeReadiness Derive(Review review, MergePolicy policy)
    {
        var opinions = CurrentOpinions(review);
        var approvals = ReviewersCasting(opinions, VerdictType.Approve);
        var changesRequested = ReviewersCasting(opinions, VerdictType.RequestChanges);
        var remaining = policy.MinApprovals > (uint)approvals.Count
            ? policy.MinApprovals - (uint)approvals.Count
            : 0;
        var unmet = UnmetReasons(policy, remaining, approvals.Count, changesRequested.Count);
        return new MergeReadiness(approvals, changesRequested, remaining, unmet);
    }

    private static List<string> UnmetReasons(
        MergePolicy policy,
        uint remaining,
        int approvals,
        int blocking)
    {
        var reasons = new List<string>();
        if (remaining > 0)
        {
            reasons.Add(
                $"Needs {remaining} more {Plural(remaining, "approval", "approvals")} ({approvals}/{policy.MinApprovals}).");
        }

        if (policy.BlockOnChangesRequested && blocking > 0)
        {
            reasons.Add($"{blocking} {Plural((uint)blocking, "reviewer", "reviewers")} requested changes.");
        }

        return reasons;
    }

    /// <summary>
    /// A reviewer's standing opinion is their latest Approve or Request Changes on
    /// the head. Comments never dismiss an earlier verdict (GitHub semantics).
    /// </summary>
    private static List<(string Uid, VerdictType Kind)> CurrentOpinions(Review review) =>
        review.VerdictsOnHead()
            .Where(cast => cast.Kind != VerdictType.Comment)
            .GroupBy(cast => cast.Actor.Uid)
            .Select(held => (Uid: held.Key, held.Last().Kind))
            .ToList();

    private static List<string> ReviewersCasting(
        IEnumerable<(string Uid, VerdictType Kind)> opinions,
        VerdictType kind) =>
        opinions.Where(held => held.Kind == kind).Select(held => held.Uid).ToList();

    private static string Plural(uint count, string one, string many) => count == 1 ? one : many;
}

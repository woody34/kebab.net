namespace Kebab.Domain;

public sealed record MergePolicy(uint MinApprovals, bool BlockOnChangesRequested)
{
    public static MergePolicy ClioDefault { get; } = new(1, true);
}

public sealed record MergeReadiness(
    IReadOnlyList<string> Approvals,
    IReadOnlyList<string> ChangesRequested,
    uint ApprovalsRemaining,
    IReadOnlyList<string> UnmetReasons,
    bool OverrideRequired)
{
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
        return new MergeReadiness(
            approvals,
            changesRequested,
            remaining,
            unmet,
            unmet.Count > 0);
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

    private static List<(string Uid, VerdictType Kind)> CurrentOpinions(Review review)
    {
        var opinions = new List<(string Uid, VerdictType Kind)>();
        foreach (var cast in review.VerdictsOnHead())
        {
            var index = opinions.FindIndex(held => held.Uid == cast.Actor.Uid);
            if (index >= 0)
            {
                opinions[index] = (cast.Actor.Uid, cast.Kind);
            }
            else
            {
                opinions.Add((cast.Actor.Uid, cast.Kind));
            }
        }

        return opinions;
    }

    private static List<string> ReviewersCasting(
        IEnumerable<(string Uid, VerdictType Kind)> opinions,
        VerdictType kind) =>
        opinions.Where(held => held.Kind == kind).Select(held => held.Uid).ToList();

    private static string Plural(uint count, string one, string many) => count == 1 ? one : many;
}

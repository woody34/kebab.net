using Kebab.Domain;

namespace Kebab.Domain.Tests;

public sealed class MergeGateTests
{
    private const string Head = "rev-1";

    private static Actor Reviewer(string uid) => new(uid, $"Reviewer {uid}", [Role.Reviewer]);

    private static Verdict VerdictBy(string uid, VerdictType kind, string at) =>
        new(kind, Reviewer(uid), Head, "Looked at it.", at);

    private static Review ReviewWith(params Verdict[] verdicts) =>
        Review.Rehydrate(
            "review-1",
            "a1",
            "reporting-an-incident",
            null,
            Head,
            [Head],
            [],
            [.. verdicts],
            "2026-06-25T00:00:00.000Z",
            "author-1");

    [Fact]
    public void Keeps_a_reviewers_standing_approval_when_they_later_comment()
    {
        var review = ReviewWith(
            VerdictBy("uid-1", VerdictType.Approve, "2026-06-25T01:00:00.000Z"),
            VerdictBy("uid-1", VerdictType.Comment, "2026-06-25T02:00:00.000Z"));

        var readiness = MergeGate.Derive(review, MergePolicy.ClioDefault);

        Assert.Equal(["uid-1"], readiness.Approvals);
        Assert.True(readiness.IsMergeable());
        Assert.False(readiness.OverrideRequired);
        Assert.Empty(readiness.UnmetReasons);
    }

    [Fact]
    public void Lets_the_last_opinion_win_between_approve_and_request_changes()
    {
        var soured = ReviewWith(
            VerdictBy("uid-1", VerdictType.Approve, "2026-06-25T01:00:00.000Z"),
            VerdictBy("uid-1", VerdictType.RequestChanges, "2026-06-25T02:00:00.000Z"));
        var souredReadiness = MergeGate.Derive(soured, MergePolicy.ClioDefault);
        Assert.Empty(souredReadiness.Approvals);
        Assert.Equal(["uid-1"], souredReadiness.ChangesRequested);
        Assert.False(souredReadiness.IsMergeable());

        var convinced = ReviewWith(
            VerdictBy("uid-1", VerdictType.RequestChanges, "2026-06-25T01:00:00.000Z"),
            VerdictBy("uid-1", VerdictType.Approve, "2026-06-25T02:00:00.000Z"));
        var convincedReadiness = MergeGate.Derive(convinced, MergePolicy.ClioDefault);
        Assert.Equal(["uid-1"], convincedReadiness.Approvals);
        Assert.Empty(convincedReadiness.ChangesRequested);
        Assert.True(convincedReadiness.IsMergeable());
    }

    [Fact]
    public void Counts_down_the_approvals_still_needed_toward_the_policy_minimum()
    {
        var policy = new MergePolicy(2, true);

        var untouched = MergeGate.Derive(ReviewWith(), policy);
        Assert.Equal(2u, untouched.ApprovalsRemaining);
        Assert.Equal(["Needs 2 more approvals (0/2)."], untouched.UnmetReasons);

        var halfway = MergeGate.Derive(
            ReviewWith(VerdictBy("uid-1", VerdictType.Approve, "2026-06-25T01:00:00.000Z")),
            policy);
        Assert.Equal(1u, halfway.ApprovalsRemaining);
        Assert.Equal(["Needs 1 more approval (1/2)."], halfway.UnmetReasons);
        Assert.True(halfway.OverrideRequired);
    }

    [Fact]
    public void Reports_requested_changes_without_blocking_when_the_policy_allows()
    {
        var review = ReviewWith(
            VerdictBy("uid-1", VerdictType.Approve, "2026-06-25T01:00:00.000Z"),
            VerdictBy("uid-2", VerdictType.RequestChanges, "2026-06-25T02:00:00.000Z"));

        var readiness = MergeGate.Derive(review, new MergePolicy(1, BlockOnChangesRequested: false));

        Assert.Equal(["uid-2"], readiness.ChangesRequested);
        Assert.True(readiness.IsMergeable());
        Assert.Empty(readiness.UnmetReasons);
    }

    [Fact]
    public void Clears_the_gate_once_the_policy_is_satisfied()
    {
        var review = ReviewWith(VerdictBy("uid-1", VerdictType.Approve, "2026-06-25T01:00:00.000Z"));

        var readiness = MergeGate.Derive(review, MergePolicy.ClioDefault);

        Assert.Equal(["uid-1"], readiness.Approvals);
        Assert.Equal(0u, readiness.ApprovalsRemaining);
        Assert.Empty(readiness.UnmetReasons);
        Assert.False(readiness.OverrideRequired);
        Assert.True(readiness.IsMergeable());
    }

    [Fact]
    public void Blocks_the_gate_while_any_reviewer_still_requests_changes()
    {
        var review = ReviewWith(
            VerdictBy("uid-1", VerdictType.Approve, "2026-06-25T01:00:00.000Z"),
            VerdictBy("uid-2", VerdictType.RequestChanges, "2026-06-25T02:00:00.000Z"));

        var readiness = MergeGate.Derive(review, MergePolicy.ClioDefault);

        Assert.Equal(["1 reviewer requested changes."], readiness.UnmetReasons);
        Assert.True(readiness.OverrideRequired);
        Assert.False(readiness.IsMergeable());
    }
}

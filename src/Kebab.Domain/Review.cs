namespace Kebab.Domain;

public enum VerdictType
{
    Approve,
    RequestChanges,
    Comment,
}

public enum ReviewState
{
    Open,
    ChangesRequested,
    Approved,
    Merged,
    Closed,
}

public static class ReviewStates
{
    public static string Label(this ReviewState state) =>
        state switch
        {
            ReviewState.Open => "Open",
            ReviewState.ChangesRequested => "Changes Requested",
            ReviewState.Approved => "Approved",
            ReviewState.Merged => "Merged",
            ReviewState.Closed => "Closed",
            _ => throw new ArgumentOutOfRangeException(nameof(state), state, null),
        };
}

public sealed record Verdict(
    VerdictType Kind,
    Actor Actor,
    string RevisionId,
    string? Comment,
    string CreatedAt);

public sealed class Review
{
    public required string Id { get; init; }
    public required string ArticleId { get; init; }
    public required string Slug { get; init; }
    public string? BaseRevisionId { get; init; }
    public required string HeadRevisionId { get; set; }
    public required List<string> CommitRevisionIds { get; init; }
    public List<string> Assignees { get; set; } = [];
    public List<Verdict> Verdicts { get; init; } = [];
    public required string CreatedAt { get; init; }
    public required string CreatedBy { get; init; }

    public IEnumerable<Verdict> VerdictsOnHead() =>
        Verdicts.Where(verdict => verdict.RevisionId == HeadRevisionId);

    public void AddCommit(string revisionId)
    {
        HeadRevisionId = revisionId;
        CommitRevisionIds.Add(revisionId);
    }

    public void AssignReviewers(IEnumerable<string> uids)
    {
        var assignees = new List<string>();
        foreach (var uid in uids)
        {
            if (!assignees.Contains(uid))
            {
                assignees.Add(uid);
            }
        }

        Assignees = assignees;
    }
}

public static class Reviews
{
    public static bool IsOpen(ArticleStatus headStatus) =>
        headStatus is ArticleStatus.InReview or ArticleStatus.Approved;

    public static Review? FirstOpen(IEnumerable<Review> reviews, Article article) =>
        reviews.FirstOrDefault(review =>
            article.Revision(review.HeadRevisionId) is { } revision && IsOpen(revision.Status));

    public static ReviewState DeriveState(Review review, Article article)
    {
        var headStatus = article.Revision(review.HeadRevisionId)?.Status;
        return headStatus switch
        {
            ArticleStatus.Published => ReviewState.Merged,
            ArticleStatus.Rejected or ArticleStatus.Archived or ArticleStatus.Superseded =>
                ReviewState.Closed,
            ArticleStatus.Approved => ReviewState.Approved,
            _ => review.VerdictsOnHead().Any(verdict => verdict.Kind == VerdictType.RequestChanges)
                ? ReviewState.ChangesRequested
                : ReviewState.Open,
        };
    }
}

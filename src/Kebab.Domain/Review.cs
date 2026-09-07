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
    private readonly List<string> _commitRevisionIds;
    private readonly List<Verdict> _verdicts;
    private List<string> _assignees;

    // Commits and verdicts are only ever appended, so everything past these
    // marks belongs to this unit of work. Assignees are replaced outright, so
    // that one needs a flag rather than a count.
    private readonly int _loadedCommits;
    private readonly int _loadedVerdicts;
    private readonly bool _stored;
    private bool _reassigned;

    private Review(
        string id,
        string articleId,
        string slug,
        string? baseRevisionId,
        string headRevisionId,
        List<string> commitRevisionIds,
        List<string> assignees,
        List<Verdict> verdicts,
        string createdAt,
        string createdBy,
        bool stored)
    {
        Id = id;
        ArticleId = articleId;
        Slug = slug;
        BaseRevisionId = baseRevisionId;
        HeadRevisionId = headRevisionId;
        _commitRevisionIds = commitRevisionIds;
        _assignees = assignees;
        _verdicts = verdicts;
        CreatedAt = createdAt;
        CreatedBy = createdBy;
        _loadedCommits = commitRevisionIds.Count;
        _loadedVerdicts = verdicts.Count;
        _stored = stored;
    }

    public string Id { get; }
    public string ArticleId { get; }
    public string Slug { get; }
    public string? BaseRevisionId { get; }
    public string HeadRevisionId { get; private set; }
    public IReadOnlyList<string> CommitRevisionIds => _commitRevisionIds;
    public IReadOnlyList<string> Assignees => _assignees;
    public IReadOnlyList<Verdict> Verdicts => _verdicts;
    public string CreatedAt { get; }
    public string CreatedBy { get; }

    /// <summary>A fresh review opened on its first commit.</summary>
    public static Review Open(
        string id,
        string articleId,
        string slug,
        string? baseRevisionId,
        string headRevisionId,
        string createdAt,
        string createdBy) =>
        new(id, articleId, slug, baseRevisionId, headRevisionId, [headRevisionId], [], [], createdAt, createdBy, stored: false);

    public static Review Rehydrate(
        string id,
        string articleId,
        string slug,
        string? baseRevisionId,
        string headRevisionId,
        IReadOnlyList<string> commitRevisionIds,
        IReadOnlyList<string> assignees,
        IReadOnlyList<Verdict> verdicts,
        string createdAt,
        string createdBy) =>
        new(
            id,
            articleId,
            slug,
            baseRevisionId,
            headRevisionId,
            [.. commitRevisionIds],
            [.. assignees],
            [.. verdicts],
            createdAt,
            createdBy,
            stored: true);

    public IEnumerable<Verdict> VerdictsOnHead() =>
        _verdicts.Where(verdict => verdict.RevisionId == HeadRevisionId);

    public void AddCommit(string revisionId)
    {
        HeadRevisionId = revisionId;
        _commitRevisionIds.Add(revisionId);
    }

    public void RecordVerdict(Verdict verdict) => _verdicts.Add(verdict);

    public void AssignReviewers(IEnumerable<string> uids)
    {
        _assignees = uids.Distinct().ToList();
        _reassigned = true;
    }

    /// <summary>
    /// What this unit of work changed, or null when it changed nothing and
    /// when the review has never been stored. See
    /// <see cref="ReviewPatch"/> for why assignees travel differently from
    /// the two append-only lists.
    /// </summary>
    public ReviewPatch? Changes()
    {
        if (!_stored)
        {
            return null;
        }

        var commits = _commitRevisionIds.Skip(_loadedCommits).ToList();
        var verdicts = _verdicts.Skip(_loadedVerdicts).ToList();
        return commits.Count == 0 && verdicts.Count == 0 && !_reassigned
            ? null
            : new ReviewPatch(HeadRevisionId, _reassigned ? _assignees : null, commits, verdicts);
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

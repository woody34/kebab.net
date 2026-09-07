namespace Kebab.Domain;

/// <summary>One revision whose status moved, carrying the version a publish stamped on it.</summary>
public sealed record RevisionMove(string RevisionId, ArticleStatus Status, string? Version);

/// <summary>
/// What changed on an article since it was loaded, in the only shapes the
/// domain can produce: revisions appended, revisions moved to a new status,
/// the published pointer, and audit entries appended.
///
/// A store that can express a partial write applies these to the stored
/// document. One that cannot rewrites the whole record, which is what every
/// store did before this existed. Either way the caller already holds the new
/// truth, so nothing is read back.
/// </summary>
public sealed record ArticlePatch(
    string? PublishedRevisionId,
    IReadOnlyList<ArticleRevision> AddedRevisions,
    IReadOnlyList<RevisionMove> MovedRevisions,
    IReadOnlyList<AuditEntry> AddedAudit);

/// <summary>
/// What changed on a review since it was loaded. Assignees are the one field
/// replaced outright rather than appended to, because assigning is a
/// set-this-list operation; null means the list was not touched.
/// </summary>
public sealed record ReviewPatch(
    string HeadRevisionId,
    IReadOnlyList<string>? Assignees,
    IReadOnlyList<string> AddedCommitRevisionIds,
    IReadOnlyList<Verdict> AddedVerdicts);

/// <summary>
/// Applies a patch to a stored record, for stores that keep the whole record
/// as one document and cannot reach inside it. Taking this path rather than
/// the caller's own copy of the entity is what keeps a patch honest: anything
/// a change forgot to describe does not survive the round trip, and the
/// conformance suite catches it.
/// </summary>
public static class Patching
{
    public static ArticleState Apply(this ArticleState stored, ArticlePatch patch)
    {
        var revisions = new List<ArticleRevision>(stored.Revisions);
        revisions.AddRange(patch.AddedRevisions);
        foreach (var move in patch.MovedRevisions)
        {
            var index = revisions.FindIndex(revision => revision.Id == move.RevisionId);
            if (index >= 0)
            {
                revisions[index] = Moved(revisions[index], move);
            }
        }

        return stored with
        {
            PublishedRevisionId = patch.PublishedRevisionId,
            Revisions = revisions,
            Audit = [.. stored.Audit, .. patch.AddedAudit],
        };
    }

    public static Review Apply(this Review stored, ReviewPatch patch) =>
        Review.Rehydrate(
            stored.Id,
            stored.ArticleId,
            stored.Slug,
            stored.BaseRevisionId,
            patch.HeadRevisionId,
            [.. stored.CommitRevisionIds, .. patch.AddedCommitRevisionIds],
            patch.Assignees ?? stored.Assignees,
            [.. stored.Verdicts, .. patch.AddedVerdicts],
            stored.CreatedAt,
            stored.CreatedBy);

    private static ArticleRevision Moved(ArticleRevision revision, RevisionMove move) =>
        ArticleRevision.Rehydrate(
            revision.Id,
            move.Status,
            revision.Body,
            revision.SourceRunId,
            revision.FeatureFlag,
            revision.Tags,
            revision.RelatedSlugs,
            revision.AssetKeys,
            revision.Notifications,
            revision.Standards,
            move.Version ?? revision.Version,
            revision.CreatedAt,
            revision.CreatedBy,
            revision.AssetSizes);
}

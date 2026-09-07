using System.Globalization;

namespace Kebab.Domain;

public sealed record AuditEntry(
    string RevisionId,
    ArticleEventType Event,
    ArticleStatus? FromStatus,
    ArticleStatus ToStatus,
    string CreatedAt,
    string CreatedBy,
    string? CreatedByName,
    IReadOnlyList<string> OverrideReasons);

/// <summary>
/// The stored parts of an article as a repository hands them back. Persistence
/// documents map through this type — they never share the domain entity.
/// </summary>
public sealed record ArticleState(
    string Id,
    string Slug,
    string Category,
    string Title,
    string? PublishedRevisionId,
    IReadOnlyList<ArticleRevision> Revisions,
    IReadOnlyList<AuditEntry> Audit);

public sealed class Article
{
    private readonly List<ArticleRevision> _revisions;
    private readonly List<AuditEntry> _audit;

    // Where the loaded record ended. Revisions and audit entries are only ever
    // appended, so everything past these marks is this unit of work's own, and
    // that is what Changes() hands a store. _movedIds names the revisions whose
    // status was driven; their final state is read back off the revision itself,
    // so two moves in one call (in review, approved, published) collapse to the
    // one status that ends up stored.
    private readonly int _loadedRevisions;
    private readonly int _loadedAudit;
    private readonly List<string> _movedIds = [];

    // False until this article has come back out of a store. A patch has
    // nothing to attach itself to before then, so Changes() stays silent and
    // callers fall through to a whole-record write.
    private readonly bool _stored;

    public Article(string id, string slug, string category, string title)
    {
        Id = id;
        Slug = slug;
        Category = category;
        Title = title;
        PublishedRevisionId = null;
        _revisions = [];
        _audit = [];
        _loadedRevisions = 0;
        _loadedAudit = 0;
        _stored = false;
    }

    private Article(ArticleState state)
    {
        Id = state.Id;
        Slug = state.Slug;
        Category = state.Category;
        Title = state.Title;
        PublishedRevisionId = state.PublishedRevisionId;
        _revisions = [.. state.Revisions];
        _audit = [.. state.Audit];
        _loadedRevisions = _revisions.Count;
        _loadedAudit = _audit.Count;
        _stored = true;
    }

    public string Id { get; }
    public string Slug { get; }
    public string Category { get; }
    public string Title { get; }
    public string? PublishedRevisionId { get; private set; }

    public IReadOnlyList<ArticleRevision> Revisions() => _revisions;

    public IReadOnlyList<AuditEntry> Audit() => _audit;

    public ArticleRevision? Revision(string revisionId) =>
        _revisions.FirstOrDefault(candidate => candidate.Id == revisionId);

    public ArticleRevision? PublishedRevision()
    {
        if (PublishedRevisionId is null)
        {
            return null;
        }

        var revision = Revision(PublishedRevisionId);
        return revision is { Status: ArticleStatus.Published } ? revision : null;
    }

    public static Article FromState(ArticleState state) => new(state);

    public ArticleState ToState() =>
        new(Id, Slug, Category, Title, PublishedRevisionId, [.. _revisions], [.. _audit]);

    /// <summary>
    /// What this unit of work changed, or null when it changed nothing and
    /// when the article has never been stored. A revision added here is not
    /// also reported as moved: the appended document already carries the
    /// status it ended on.
    /// </summary>
    public ArticlePatch? Changes()
    {
        if (!_stored)
        {
            return null;
        }

        var added = _revisions.Skip(_loadedRevisions).ToList();
        var audit = _audit.Skip(_loadedAudit).ToList();
        var addedIds = added.Select(revision => revision.Id).ToHashSet(StringComparer.Ordinal);
        var moved = _movedIds
            .Distinct(StringComparer.Ordinal)
            .Where(id => !addedIds.Contains(id))
            .Select(Revision)
            .OfType<ArticleRevision>()
            .Select(revision => new RevisionMove(revision.Id, revision.Status, revision.Version))
            .ToList();

        return added.Count == 0 && audit.Count == 0 && moved.Count == 0
            ? null
            : new ArticlePatch(PublishedRevisionId, added, moved, audit);
    }

    public Result<AuditEntry, DomainError> AddRevision(NewRevision revision, Actor actor, string? at = null)
    {
        if (Revision(revision.Id) is not null)
        {
            return Result<AuditEntry, DomainError>.Err(new DomainError.DuplicateRevision(revision.Id));
        }

        var ingested = revision.ToRevision();
        var entry = CreateEntry(ingested.Id, null, ingested.Status, actor, [], at);
        _revisions.Add(ingested);
        _audit.Add(entry);
        return Result<AuditEntry, DomainError>.Ok(entry);
    }

    public Result<AuditEntry, DomainError> Transition(
        string revisionId,
        ArticleStatus to,
        Actor actor,
        string? at = null) =>
        Decide(revisionId, to, actor, [], at);

    public Result<AuditEntry, DomainError> OverrideMergeGate(
        string revisionId,
        ArticleStatus to,
        Actor actor,
        MergeReadiness readiness,
        string? at = null) =>
        Decide(revisionId, to, actor, readiness.UnmetReasons, at);

    private Result<AuditEntry, DomainError> Decide(
        string revisionId,
        ArticleStatus to,
        Actor actor,
        IReadOnlyList<string> overrideReasons,
        string? at)
    {
        var revision = Revision(revisionId);
        var from = CheckMove(revision, revisionId, to, actor);
        if (!from.IsOk)
        {
            return Result<AuditEntry, DomainError>.Err(from.Error!);
        }

        var version = to == ArticleStatus.Published
            ? Versioning.NextPublishedVersion(this, revision!.Body)
            : null;
        PublishedRevisionId = NextPublishedRevisionId(revisionId, to);
        revision!.MoveTo(to, version);
        _movedIds.Add(revisionId);
        var entry = CreateEntry(revisionId, from.Value, to, actor, overrideReasons, at);
        _audit.Add(entry);
        return Result<AuditEntry, DomainError>.Ok(entry);
    }

    private static Result<ArticleStatus, DomainError> CheckMove(
        ArticleRevision? revision,
        string revisionId,
        ArticleStatus to,
        Actor actor)
    {
        if (!actor.MayDrive(to))
        {
            return Result<ArticleStatus, DomainError>.Err(
                new DomainError.NotPermitted(actor.RoleLabels(), revisionId, to));
        }

        if (revision is null)
        {
            return Result<ArticleStatus, DomainError>.Err(new DomainError.RevisionNotFound(revisionId));
        }

        if (!revision.Status.MayMoveTo(to))
        {
            return Result<ArticleStatus, DomainError>.Err(
                new DomainError.IllegalTransition(revision.Status, to, revisionId));
        }

        return Result<ArticleStatus, DomainError>.Ok(revision.Status);
    }

    private string? NextPublishedRevisionId(string revisionId, ArticleStatus to) =>
        to switch
        {
            ArticleStatus.Published => revisionId,
            ArticleStatus.Archived when PublishedRevisionId == revisionId => null,
            _ => PublishedRevisionId,
        };

    private static AuditEntry CreateEntry(
        string revisionId,
        ArticleStatus? fromStatus,
        ArticleStatus toStatus,
        Actor actor,
        IReadOnlyList<string> overrideReasons,
        string? at) =>
        new(
            revisionId,
            toStatus.Event(),
            fromStatus,
            toStatus,
            at ?? DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture),
            actor.Uid,
            actor.Name,
            overrideReasons);
}

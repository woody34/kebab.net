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

    public Article(string id, string slug, string category, string title)
    {
        Id = id;
        Slug = slug;
        Category = category;
        Title = title;
        PublishedRevisionId = null;
        _revisions = [];
        _audit = [];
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

    public Result<AuditEntry, DomainError> AddRevision(NewRevision revision, Actor actor)
    {
        if (Revision(revision.Id) is not null)
        {
            return Result<AuditEntry, DomainError>.Err(new DomainError.DuplicateRevision(revision.Id));
        }

        var ingested = revision.ToRevision();
        var entry = CreateEntry(ingested.Id, null, ingested.Status, actor, []);
        _revisions.Add(ingested);
        _audit.Add(entry);
        return Result<AuditEntry, DomainError>.Ok(entry);
    }

    public Result<AuditEntry, DomainError> Transition(string revisionId, ArticleStatus to, Actor actor) =>
        Decide(revisionId, to, actor, []);

    public Result<AuditEntry, DomainError> OverrideMergeGate(
        string revisionId,
        ArticleStatus to,
        Actor actor,
        MergeReadiness readiness) =>
        Decide(revisionId, to, actor, readiness.UnmetReasons);

    private Result<AuditEntry, DomainError> Decide(
        string revisionId,
        ArticleStatus to,
        Actor actor,
        IReadOnlyList<string> overrideReasons)
    {
        var from = CheckMove(revisionId, to, actor);
        if (!from.IsOk)
        {
            return Result<AuditEntry, DomainError>.Err(from.Error!);
        }

        var version = VersionOnPublish(revisionId, to);
        PublishedRevisionId = NextPublishedRevisionId(revisionId, to);
        Apply(revisionId, to, version);
        var entry = CreateEntry(revisionId, from.Value, to, actor, overrideReasons);
        _audit.Add(entry);
        return Result<AuditEntry, DomainError>.Ok(entry);
    }

    private Result<ArticleStatus, DomainError> CheckMove(string revisionId, ArticleStatus to, Actor actor)
    {
        if (!actor.MayDrive(to))
        {
            return Result<ArticleStatus, DomainError>.Err(
                new DomainError.NotPermitted(actor.RoleLabels(), revisionId, to));
        }

        var revision = Revision(revisionId);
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

    private string? VersionOnPublish(string revisionId, ArticleStatus to)
    {
        if (to != ArticleStatus.Published)
        {
            return null;
        }

        var revision = Revision(revisionId);
        return revision is null ? null : Versioning.NextPublishedVersion(this, revision.Body);
    }

    private string? NextPublishedRevisionId(string revisionId, ArticleStatus to) =>
        to switch
        {
            ArticleStatus.Published => revisionId,
            ArticleStatus.Archived when PublishedRevisionId == revisionId => null,
            _ => PublishedRevisionId,
        };

    private void Apply(string revisionId, ArticleStatus to, string? version)
    {
        var revision = _revisions.FirstOrDefault(candidate => candidate.Id == revisionId);
        if (revision is null)
        {
            return;
        }

        revision.MoveTo(to, version);
    }

    private static AuditEntry CreateEntry(
        string revisionId,
        ArticleStatus? fromStatus,
        ArticleStatus toStatus,
        Actor actor,
        IReadOnlyList<string> overrideReasons) =>
        new(
            revisionId,
            toStatus.Event(),
            fromStatus,
            toStatus,
            DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ"),
            actor.Uid,
            actor.Name,
            overrideReasons);
}

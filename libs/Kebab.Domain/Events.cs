namespace Kebab.Domain;

public sealed record EventActor(string Uid, string? Name);

/// <summary>
/// Versioned envelope published at domain seams. The JSON shape — not these
/// types — is the third-party contract. Consumers are idempotent on event id.
/// Assets travel as a claim check, never as bytes.
/// </summary>
public sealed record DomainEvent(
    string EventId,
    int Version,
    string AggregateType,
    string AggregateId,
    ulong Sequence,
    string OccurredAt,
    EventActor? Actor,
    string Type,
    object Payload)
{
    public const int ContractVersion = 1;
    public const string ArticleAggregate = "article";
    public const string VerificationAggregate = "verification";
    public const string SessionAggregate = "session";

    public static DomainEvent Record(
        string type,
        string aggregateType,
        string aggregateId,
        string occurredAt,
        EventActor? actor,
        object payload) =>
        new(
            Guid.NewGuid().ToString(),
            ContractVersion,
            aggregateType,
            aggregateId,
            Sequence: 0,
            occurredAt,
            actor,
            type,
            payload);

    public DomainEvent WithSequence(ulong sequence) => this with { Sequence = sequence };
}

public static class DomainEventTypes
{
    public const string RevisionIngested = "article.revision-ingested";
    public const string SubmittedForReview = "article.submitted-for-review";
    public const string Approved = "article.approved";
    public const string Rejected = "article.rejected";
    public const string Published = "article.published";
    public const string Archived = "article.archived";
    public const string Superseded = "article.superseded";
    public const string VerdictRecorded = "review.verdict-recorded";
    public const string VerificationReported = "verification.reported";
    public const string SessionSignedIn = "session.signed-in";
}

public sealed record AssetClaim(string Key, string Sha256, string ContentType);

public sealed record StatusChangedPayload(
    string RevisionId,
    string? FromStatus,
    string ToStatus,
    string? Version,
    string? PublishedRevisionId);

public sealed record PublishedNotification(
    uint StepIndex,
    string Channel,
    string? TemplateId,
    string? Subject,
    string RecipientRole,
    string PayloadFilename,
    string? PreviewHtml,
    string? TemplateVersion);

public sealed record PublishedStandard(
    string Reference,
    string Claim,
    string? Note,
    uint? StepIndex);

public sealed record RevisionIngestedPayload(
    string Slug,
    string Category,
    string Title,
    string RevisionId,
    string Body,
    string? SourceRunId,
    string? FeatureFlag,
    IReadOnlyList<string> Tags,
    IReadOnlyList<string> RelatedSlugs,
    IReadOnlyList<AssetClaim> Assets,
    IReadOnlyList<PublishedNotification> Notifications,
    IReadOnlyList<PublishedStandard> Standards,
    string CreatedAt,
    string CreatedBy);

public sealed record VerdictRecordedPayload(
    string ReviewId,
    string RevisionId,
    string Kind,
    string? Comment);

public sealed record VerificationReportedPayload(
    string Slug,
    string Outcome,
    string? RunId,
    string ReportedAt);

public sealed record SessionSignedInPayload(string? Email, IReadOnlyList<string> Roles);

public interface IEventPublisher
{
    Task Publish(DomainEvent envelope);
}

public sealed class NullEventPublisher : IEventPublisher
{
    public Task Publish(DomainEvent envelope) => Task.CompletedTask;
}

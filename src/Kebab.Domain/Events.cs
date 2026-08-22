namespace Kebab.Domain;

/// <summary>
/// Versioned envelope published at domain seams. Consumers are idempotent on event id.
/// </summary>
public sealed record DomainEvent(
    string EventId,
    string Type,
    int Version,
    string AggregateId,
    string OccurredAt,
    string Actor,
    IReadOnlyDictionary<string, string> Payload);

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
}

public interface IEventPublisher
{
    Task Publish(DomainEvent envelope);
}

public sealed class NullEventPublisher : IEventPublisher
{
    public Task Publish(DomainEvent envelope) => Task.CompletedTask;
}

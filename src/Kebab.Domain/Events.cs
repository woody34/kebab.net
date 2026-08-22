namespace Kebab.Domain;

/// <summary>
/// Who caused a published fact. Roles stay off the bus.
/// </summary>
public sealed record EventActor(string Uid, string? Name);

/// <summary>
/// Versioned envelope published at domain seams. Consumers are idempotent on event id.
/// Assets travel as a claim check in <see cref="Payload"/>, never as bytes.
/// </summary>
public sealed record DomainEvent(
    string EventId,
    string Type,
    int Version,
    string AggregateId,
    string OccurredAt,
    EventActor? Actor,
    IReadOnlyDictionary<string, string> Payload)
{
    public const int ContractVersion = 1;

    public static DomainEvent Record(
        string type,
        string aggregateId,
        string occurredAt,
        EventActor? actor,
        IReadOnlyDictionary<string, string>? payload = null) =>
        new(
            Guid.NewGuid().ToString(),
            type,
            ContractVersion,
            aggregateId,
            occurredAt,
            actor,
            payload ?? new Dictionary<string, string>());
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
}

public interface IEventPublisher
{
    Task Publish(DomainEvent envelope);
}

public sealed class NullEventPublisher : IEventPublisher
{
    public Task Publish(DomainEvent envelope) => Task.CompletedTask;
}

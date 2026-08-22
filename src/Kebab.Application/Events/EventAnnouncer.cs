using Kebab.Domain;

namespace Kebab.Application;

/// <summary>
/// Publishes after a store accepted the write. A publish failure is swallowed so
/// the author does not lose a committed revision; consumers must tolerate gaps
/// until an outbox exists.
/// </summary>
public sealed class EventAnnouncer(IEventPublisher publisher)
{
    public async Task Announce(params DomainEvent?[] events)
    {
        foreach (var envelope in events)
        {
            if (envelope is null)
            {
                continue;
            }

            try
            {
                await publisher.Publish(envelope);
            }
            catch
            {
                // Spike trade: the store is the source of truth.
            }
        }
    }

    public static DomainEvent StatusChanged(
        string type,
        Article article,
        AuditEntry entry) =>
        DomainEvent.Record(
            type,
            article.Id,
            entry.CreatedAt,
            new EventActor(entry.CreatedBy, entry.CreatedByName),
            new Dictionary<string, string>
            {
                ["revisionId"] = entry.RevisionId,
                ["slug"] = article.Slug,
                ["from"] = entry.FromStatus?.Label() ?? "",
                ["to"] = entry.ToStatus.Label(),
            });

    public static DomainEvent Ingested(Article article, ArticleRevision revision, string at) =>
        DomainEvent.Record(
            DomainEventTypes.RevisionIngested,
            article.Id,
            at,
            new EventActor(revision.CreatedBy, "Docs pipeline"),
            new Dictionary<string, string>
            {
                ["revisionId"] = revision.Id,
                ["slug"] = article.Slug,
                ["category"] = article.Category,
                ["title"] = article.Title,
                ["assets"] = string.Join(",", revision.AssetKeys),
            });

    public static DomainEvent Verdict(Article article, Review review, Verdict verdict) =>
        DomainEvent.Record(
            DomainEventTypes.VerdictRecorded,
            article.Id,
            verdict.CreatedAt,
            new EventActor(verdict.Actor.Uid, verdict.Actor.Name),
            new Dictionary<string, string>
            {
                ["reviewId"] = review.Id,
                ["revisionId"] = verdict.RevisionId,
                ["kind"] = verdict.Kind.ToString(),
            });

    public static DomainEvent Verification(VerificationEntry entry) =>
        DomainEvent.Record(
            DomainEventTypes.VerificationReported,
            entry.Slug,
            entry.ReportedAt,
            null,
            new Dictionary<string, string>
            {
                ["slug"] = entry.Slug,
                ["outcome"] = entry.Outcome.Label(),
                ["runId"] = entry.RunId ?? "",
            });

    public static string TypeFor(ArticleStatus status) =>
        status switch
        {
            ArticleStatus.InReview => DomainEventTypes.SubmittedForReview,
            ArticleStatus.Approved => DomainEventTypes.Approved,
            ArticleStatus.Rejected => DomainEventTypes.Rejected,
            ArticleStatus.Published => DomainEventTypes.Published,
            ArticleStatus.Archived => DomainEventTypes.Archived,
            ArticleStatus.Superseded => DomainEventTypes.Superseded,
            _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
        };
}

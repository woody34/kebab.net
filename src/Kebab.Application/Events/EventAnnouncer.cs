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
        AuditEntry entry)
    {
        var revision = article.Revision(entry.RevisionId);
        return DomainEvent.Record(
            type,
            DomainEvent.ArticleAggregate,
            article.Id,
            entry.CreatedAt,
            new EventActor(entry.CreatedBy, entry.CreatedByName),
            new StatusChangedPayload(
                entry.RevisionId,
                entry.FromStatus?.Label(),
                entry.ToStatus.Label(),
                revision?.Version,
                article.PublishedRevisionId));
    }

    public static DomainEvent Ingested(
        Article article,
        ArticleRevision revision,
        IReadOnlyDictionary<string, string> hashes,
        string at) =>
        DomainEvent.Record(
            DomainEventTypes.RevisionIngested,
            DomainEvent.ArticleAggregate,
            article.Id,
            at,
            new EventActor(revision.CreatedBy, "Docs pipeline"),
            new RevisionIngestedPayload(
                article.Slug,
                article.Category,
                article.Title,
                revision.Id,
                revision.Body,
                revision.SourceRunId,
                revision.FeatureFlag,
                revision.Tags,
                revision.RelatedSlugs,
                revision.AssetKeys.Select(key => new AssetClaim(
                    key,
                    HashFor(key, hashes),
                    ContentTypeFor(key))).ToList(),
                revision.Notifications.Select(PublishedNotificationFor).ToList(),
                revision.Standards.Select(PublishedStandardFor).ToList(),
                revision.CreatedAt,
                revision.CreatedBy));

    public static DomainEvent Verdict(Article article, Review review, Verdict verdict) =>
        DomainEvent.Record(
            DomainEventTypes.VerdictRecorded,
            DomainEvent.ArticleAggregate,
            article.Id,
            verdict.CreatedAt,
            new EventActor(verdict.Actor.Uid, verdict.Actor.Name),
            new VerdictRecordedPayload(
                review.Id,
                verdict.RevisionId,
                verdict.Kind switch
                {
                    VerdictType.Approve => "Approve",
                    VerdictType.RequestChanges => "Request Changes",
                    _ => "Comment",
                },
                verdict.Comment));

    public static DomainEvent Verification(VerificationEntry entry) =>
        DomainEvent.Record(
            DomainEventTypes.VerificationReported,
            DomainEvent.VerificationAggregate,
            entry.Slug,
            entry.ReportedAt,
            null,
            new VerificationReportedPayload(
                entry.Slug,
                entry.Outcome.Label(),
                entry.RunId,
                entry.ReportedAt));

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

    private static PublishedNotification PublishedNotificationFor(RevisionNotification note) =>
        new(
            note.StepIndex,
            note.Channel switch
            {
                NotificationChannel.Email => "Email",
                NotificationChannel.Sms => "Sms",
                NotificationChannel.Slack => "Slack",
                _ => throw new ArgumentOutOfRangeException(nameof(note), note.Channel, null),
            },
            note.TemplateId,
            note.Subject,
            note.RecipientRole,
            note.PayloadFilename,
            note.PreviewHtml,
            note.TemplateVersion);

    private static PublishedStandard PublishedStandardFor(StandardCitation citation) =>
        new(
            citation.Reference,
            citation.Claim switch
            {
                StandardClaim.Supports => "Supports",
                StandardClaim.Enables => "Enables",
                StandardClaim.ProvidesEvidenceFor => "provides-evidence-for",
                _ => throw new ArgumentOutOfRangeException(nameof(citation), citation.Claim, null),
            },
            citation.Note,
            citation.StepIndex);

    private static string HashFor(string key, IReadOnlyDictionary<string, string> hashes)
    {
        var filename = key.Contains('/', StringComparison.Ordinal) ? key[(key.LastIndexOf('/') + 1)..] : key;
        if (hashes.TryGetValue(filename, out var digest) && digest.StartsWith("sha256:", StringComparison.Ordinal))
        {
            return digest;
        }

        return digest is null ? "sha256:" + new string('0', 64) : "sha256:" + digest;
    }

    private static string ContentTypeFor(string key) =>
        Path.GetExtension(key).ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".webp" => "image/webp",
            ".gif" => "image/gif",
            ".mp4" => "video/mp4",
            ".webm" => "video/webm",
            ".vtt" => "text/vtt",
            _ => "application/octet-stream",
        };
}

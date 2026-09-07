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
                    AssetFiles.ContentTypeFor(key))).ToList(),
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
                entry.Outcome.Wire(),
                entry.RunId,
                entry.ReportedAt));

    public static DomainEvent SignedIn(Session session, string occurredAt) =>
        DomainEvent.Record(
            DomainEventTypes.SessionSignedIn,
            DomainEvent.SessionAggregate,
            session.Uid,
            occurredAt,
            new EventActor(session.Uid, session.Name),
            new SessionSignedInPayload(
                session.Email,
                session.Roles.Select(role => role.Label()).ToList()));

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

    // The channel and claim spellings below are pinned by
    // kebab-events.v1.schema.json — the third-party contract — and are written
    // here exactly once. They intentionally differ from the domain Wire()
    // vocabulary (lowercase steps.json input) and must not drift toward it.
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
        if (hashes.TryGetValue(AssetFiles.BasenameOf(key), out var digest))
        {
            return digest.StartsWith("sha256:", StringComparison.Ordinal) ? digest : "sha256:" + digest;
        }

        // The schema requires assetClaim.sha256, so a claim for an asset whose
        // digest was not part of this ingest carries an explicit all-zeros
        // sentinel rather than omitting the field or inventing a hash.
        return "sha256:" + new string('0', 64);
    }
}

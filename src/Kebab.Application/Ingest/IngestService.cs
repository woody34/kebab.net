using System.Security.Cryptography;
using Kebab.Contract;
using Kebab.Domain;

namespace Kebab.Application;

public sealed record IngestRequest(
    ArticleStepsJson Steps,
    IReadOnlyDictionary<string, byte[]> Assets,
    bool RequireReferencedAssets = false);

public sealed record IngestOutcome(
    string ArticleId,
    string Slug,
    string RevisionId,
    bool Created,
    bool Deduped,
    bool NoChange,
    IReadOnlyList<string> UnresolvedRelatedSlugs);

public abstract record IngestError(string Message)
{
    public sealed record AssetsMissing(IReadOnlyList<string> Missing)
        : IngestError($"Ingest zip is missing referenced asset(s): {string.Join(", ", Missing)}");

    public sealed record SlugConflict(string Slug)
        : IngestError($"An article with slug \"{Slug}\" already exists");

    public sealed record Domain(DomainError Inner) : IngestError(Inner.Message);

    public sealed record Port(PortError Inner) : IngestError(Inner.Message);
}

public sealed class IngestService(
    IArticleRepository articles,
    IReviewRepository reviews,
    IAssetStore assets,
    IEventPublisher events,
    // Optional: measuring is an enhancement to what the reader can render, not
    // a precondition of accepting an article. Without it, sizes stay unknown
    // and the reader falls back to laying out without a reserved box.
    IImageCodec? images = null)
{
    private static readonly Actor Pipeline = new("docs-pipeline", "Docs pipeline", [Role.Admin]);

    /// <summary>
    /// Bodies stored here are served over HTTP by the reader, where the
    /// builder's portable <c>./_images</c> form resolves against the SPA's
    /// base href to a path no route owns — a 404 and a broken image on the
    /// page. A referenced medium whose bytes never arrived is named as missing
    /// instead, which is the truth and shows up in review.
    /// </summary>
    private static readonly BuildArticleOptions StoredBodyOptions =
        new(OmitUnresolvedMedia: true);
    private readonly EventAnnouncer _events = new(events);

    public async Task<Result<IngestOutcome, IngestError>> Ingest(IngestRequest request)
    {
        if (request.RequireReferencedAssets || request.Assets.Count > 0)
        {
            var missing = ReferencedMedia(request.Steps)
                .Concat(ReferencedPayloads(request.Steps))
                .Where(filename => !request.Assets.ContainsKey(filename))
                .Distinct(StringComparer.Ordinal)
                .ToList();
            if (missing.Count > 0)
            {
                return Result<IngestOutcome, IngestError>.Err(new IngestError.AssetsMissing(missing));
            }
        }

        var hashes = request.Assets.ToDictionary(
            entry => entry.Key,
            entry => DigestOf(entry.Value),
            StringComparer.Ordinal);
        var unresolved = await UnresolvedRelatedSlugs(request.Steps);
        if (!unresolved.IsOk)
        {
            return Result<IngestOutcome, IngestError>.Err(MapPort(unresolved.Error!));
        }

        var at = Clock.Now();
        var existing = await articles.FindBySlug(request.Steps.Slug);
        if (!existing.IsOk)
        {
            return Result<IngestOutcome, IngestError>.Err(MapPort(existing.Error!));
        }

        return existing.Value is { } article
            ? await AppendRevision(request, article, hashes, unresolved.Value!, at)
            : await CreateArticle(request, hashes, unresolved.Value!, at);
    }

    private async Task<Result<IngestOutcome, IngestError>> AppendRevision(
        IngestRequest request,
        Article existing,
        IReadOnlyDictionary<string, string> hashes,
        IReadOnlyList<string> unresolved,
        string at)
    {
        if (ReplayedRevision(existing, request.Steps) is { } replayed)
        {
            return Result<IngestOutcome, IngestError>.Ok(Settled(existing, replayed, unresolved, deduped: true));
        }

        var open = await reviews.FindOpenByArticle(existing);
        if (!open.IsOk)
        {
            return Result<IngestOutcome, IngestError>.Err(MapPort(open.Error!));
        }

        var unchanged = await UnchangedBase(existing, open.Value, request, hashes);
        if (!unchanged.IsOk)
        {
            return Result<IngestOutcome, IngestError>.Err(unchanged.Error!);
        }

        if (unchanged.Value is { } same)
        {
            return Result<IngestOutcome, IngestError>.Ok(Settled(existing, same, unresolved, noChange: true));
        }

        var revisionId = Guid.NewGuid().ToString();
        var composed = await ComposeRevision(request, revisionId, at);
        if (!composed.IsOk)
        {
            return Result<IngestOutcome, IngestError>.Err(composed.Error!);
        }

        if (open.Value is { } review)
        {
            var superseded = existing.Transition(review.HeadRevisionId, ArticleStatus.Superseded, Pipeline);
            if (!superseded.IsOk)
            {
                return Result<IngestOutcome, IngestError>.Err(new IngestError.Domain(superseded.Error!));
            }
        }

        var ingested = existing.AddRevision(composed.Value!, Pipeline);
        if (!ingested.IsOk)
        {
            return Result<IngestOutcome, IngestError>.Err(new IngestError.Domain(ingested.Error!));
        }

        // One new revision, one superseded status, and the audit entries for
        // both. Saving would rewrite every earlier revision body to add one.
        var saved = await articles.Update(existing);
        if (!saved.IsOk)
        {
            return Result<IngestOutcome, IngestError>.Err(MapPort(saved.Error!));
        }

        var recorded = await RecordCommit(saved.Value!, open.Value, revisionId, at);
        if (!recorded.IsOk)
        {
            return Result<IngestOutcome, IngestError>.Err(recorded.Error!);
        }

        await AnnounceIngest(saved.Value!, revisionId, hashes, at, open.Value is not null);
        return Result<IngestOutcome, IngestError>.Ok(Written(saved.Value!, revisionId, unresolved, created: false));
    }

    private async Task<Result<IngestOutcome, IngestError>> CreateArticle(
        IngestRequest request,
        IReadOnlyDictionary<string, string> hashes,
        IReadOnlyList<string> unresolved,
        string at)
    {
        var shell = new Article(
            Guid.NewGuid().ToString(),
            request.Steps.Slug,
            request.Steps.Category,
            request.Steps.Title);
        var created = await articles.Create(shell);
        if (!created.IsOk)
        {
            return Result<IngestOutcome, IngestError>.Err(MapPort(created.Error!));
        }

        var article = created.Value!;
        var revisionId = Guid.NewGuid().ToString();
        var composed = await ComposeRevision(request, revisionId, at);
        if (!composed.IsOk)
        {
            return Result<IngestOutcome, IngestError>.Err(composed.Error!);
        }

        var ingested = article.AddRevision(composed.Value!, Pipeline);
        if (!ingested.IsOk)
        {
            return Result<IngestOutcome, IngestError>.Err(new IngestError.Domain(ingested.Error!));
        }

        var saved = await articles.Update(article);
        if (!saved.IsOk)
        {
            return Result<IngestOutcome, IngestError>.Err(MapPort(saved.Error!));
        }

        var recorded = await RecordCommit(saved.Value!, null, revisionId, at);
        if (!recorded.IsOk)
        {
            return Result<IngestOutcome, IngestError>.Err(recorded.Error!);
        }

        await AnnounceIngest(saved.Value!, revisionId, hashes, at, superseded: false);
        return Result<IngestOutcome, IngestError>.Ok(Written(saved.Value!, revisionId, unresolved, created: true));
    }

    private async Task<Result<NewRevision, IngestError>> ComposeRevision(
        IngestRequest request,
        string revisionId,
        string at)
    {
        var urls = new Dictionary<string, string>(StringComparer.Ordinal);
        var keys = new List<string>();
        var sizes = new List<AssetSize>();
        foreach (var filename in ReferencedMedia(request.Steps))
        {
            if (!request.Assets.TryGetValue(filename, out var bytes))
            {
                continue;
            }

            var key = $"{request.Steps.Slug}/{revisionId}/{filename}";
            var stored = await assets.Put(key, bytes);
            if (!stored.IsOk)
            {
                return Result<NewRevision, IngestError>.Err(MapPort(stored.Error!));
            }

            urls[filename] = stored.Value!;
            keys.Add(key);

            // Decode once, here, rather than on every page view. Video and SVG
            // simply measure as nothing.
            if (images?.Measure(bytes) is { } size)
            {
                sizes.Add(new AssetSize(key, size.Width, size.Height));
            }
        }

        return Result<NewRevision, IngestError>.Ok(new NewRevision(
            revisionId,
            ArticleBodyBuilder.Build(request.Steps, urls, StoredBodyOptions),
            request.Steps.SourceRunId,
            request.Steps.FeatureFlag,
            request.Steps.Tags ?? [],
            request.Steps.RelatedSlugs ?? [],
            keys,
            RevisionNotifications(request.Steps),
            RevisionStandards(request.Steps),
            at,
            Pipeline.Uid,
            sizes));
    }

    private async Task<Result<ArticleRevision?, IngestError>> UnchangedBase(
        Article article,
        Review? openReview,
        IngestRequest request,
        IReadOnlyDictionary<string, string> hashes)
    {
        var incoming = IncomingFingerprint(request, hashes);
        var head = openReview is null ? null : article.Revision(openReview.HeadRevisionId);
        foreach (var candidate in new[] { head, article.PublishedRevision() }.OfType<ArticleRevision>())
        {
            var stored = await StoredFingerprint(candidate);
            if (!stored.IsOk)
            {
                return Result<ArticleRevision?, IngestError>.Err(stored.Error!);
            }

            if (stored.Value is { } fingerprint && fingerprint == incoming)
            {
                return Result<ArticleRevision?, IngestError>.Ok(candidate);
            }
        }

        return Result<ArticleRevision?, IngestError>.Ok(null);
    }

    /// <summary>
    /// Fingerprints unconditionally — a revision without media still has a
    /// meaningful body/tags/notifications identity, so a screenshot-less
    /// re-ingest can settle as no-change. Only a lost asset (bytes gone from
    /// the store) makes a fingerprint impossible.
    /// </summary>
    private async Task<Result<string?, IngestError>> StoredFingerprint(ArticleRevision revision)
    {
        var body = revision.Body;
        var media = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var key in revision.AssetKeys)
        {
            var bytes = await assets.Get(key);
            if (!bytes.IsOk)
            {
                return Result<string?, IngestError>.Err(MapPort(bytes.Error!));
            }

            if (bytes.Value is null)
            {
                return Result<string?, IngestError>.Ok(null);
            }

            var hash = DigestOf(bytes.Value);
            body = body.Replace(assets.UrlFor(key), hash, StringComparison.Ordinal);
            media[AssetFiles.BasenameOf(key)] = hash;
        }

        return Result<string?, IngestError>.Ok(Fingerprint(
            body,
            media,
            revision.Notifications,
            revision.FeatureFlag,
            revision.Tags,
            revision.RelatedSlugs));
    }

    private static string IncomingFingerprint(
        IngestRequest request,
        IReadOnlyDictionary<string, string> hashes)
    {
        var digestUrls = new Dictionary<string, string>(StringComparer.Ordinal);
        var media = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var filename in ReferencedMedia(request.Steps))
        {
            // A referenced medium without supplied bytes (bare JSON ingest)
            // simply contributes nothing — mirroring the stored side, which
            // never persisted an asset for it either.
            if (!hashes.TryGetValue(filename, out var hash))
            {
                continue;
            }

            digestUrls[filename] = hash;
            media[filename] = hash;
        }

        return Fingerprint(
            ArticleBodyBuilder.Build(request.Steps, digestUrls, StoredBodyOptions),
            media,
            RevisionNotifications(request.Steps),
            request.Steps.FeatureFlag,
            request.Steps.Tags ?? [],
            request.Steps.RelatedSlugs ?? []);
    }

    private static string Fingerprint(
        string body,
        SortedDictionary<string, string> media,
        IReadOnlyList<RevisionNotification> notifications,
        string? featureFlag,
        IReadOnlyList<string> tags,
        IReadOnlyList<string> relatedSlugs) =>
        string.Join(
            "\n",
            [
                body,
                string.Join("|", media.Select(entry => $"{entry.Key}={entry.Value}")),
                string.Join("|", notifications.Select(note => $"{note.StepIndex}:{note.Channel}:{note.PayloadFilename}")),
                featureFlag ?? "",
                string.Join(",", tags),
                string.Join(",", relatedSlugs),
            ]);

    private async Task<Result<bool, IngestError>> RecordCommit(
        Article article,
        Review? openReview,
        string revisionId,
        string at)
    {
        Result<Review, PortError> saved;
        if (openReview is { } review)
        {
            review.AddCommit(revisionId);
            saved = await reviews.Update(review);
        }
        else
        {
            saved = await reviews.Save(Review.Open(
                Guid.NewGuid().ToString(),
                article.Id,
                article.Slug,
                article.PublishedRevisionId,
                revisionId,
                at,
                Pipeline.Uid));
        }

        return saved.IsOk
            ? Result<bool, IngestError>.Ok(true)
            : Result<bool, IngestError>.Err(MapPort(saved.Error!));
    }

    private async Task<Result<IReadOnlyList<string>, PortError>> UnresolvedRelatedSlugs(ArticleStepsJson steps)
    {
        var unresolved = new List<string>();
        foreach (var slug in steps.RelatedSlugs ?? [])
        {
            var found = await articles.FindBySlug(slug);
            if (!found.IsOk)
            {
                return found.Map(_ => (IReadOnlyList<string>)unresolved);
            }

            if (found.Value?.PublishedRevision() is null)
            {
                unresolved.Add(slug);
            }
        }

        return Result<IReadOnlyList<string>, PortError>.Ok(unresolved);
    }

    private static ArticleRevision? ReplayedRevision(Article article, ArticleStepsJson steps)
    {
        if (steps.SourceRunId is null)
        {
            return null;
        }

        return article.Revisions().FirstOrDefault(revision =>
            revision.SourceRunId == steps.SourceRunId && revision.Status == ArticleStatus.InReview);
    }

    private static IngestOutcome Settled(
        Article article,
        ArticleRevision revision,
        IReadOnlyList<string> unresolved,
        bool deduped = false,
        bool noChange = false) =>
        new(article.Id, article.Slug, revision.Id, false, deduped, noChange, unresolved);

    private static IngestOutcome Written(
        Article article,
        string revisionId,
        IReadOnlyList<string> unresolved,
        bool created) =>
        new(article.Id, article.Slug, revisionId, created, false, false, unresolved);

    public static IReadOnlyList<string> ReferencedMedia(ArticleStepsJson steps)
    {
        var names = steps.Steps.Select(step => step.ScreenshotFilename).ToList();
        if (steps.Video is { } video)
        {
            names.Add(video.Filename);
            if (video.CaptionsFilename is { } captions)
            {
                names.Add(captions);
            }
        }

        return names;
    }

    public static IReadOnlyList<string> ReferencedPayloads(ArticleStepsJson steps) =>
        steps.Steps
            .SelectMany(step => step.Notifications ?? [])
            .Select(note => note.PayloadFilename)
            .ToList();

    private static List<RevisionNotification> RevisionNotifications(ArticleStepsJson steps)
    {
        var notes = new List<RevisionNotification>();
        for (var index = 0; index < steps.Steps.Count; index++)
        {
            foreach (var note in steps.Steps[index].Notifications ?? [])
            {
                notes.Add(new RevisionNotification(
                    (uint)(index + 1),
                    ChannelFor(note.Channel),
                    note.TemplateId,
                    note.Subject,
                    note.RecipientRole,
                    note.PayloadFilename,
                    null,
                    null,
                    null));
            }
        }

        return notes;
    }

    private static List<Domain.StandardCitation> RevisionStandards(ArticleStepsJson steps)
    {
        var citations = new List<Domain.StandardCitation>();
        foreach (var citation in steps.Standards ?? [])
        {
            citations.Add(new Domain.StandardCitation(citation.Reference, MapClaim(citation.Claim), citation.Note, null));
        }

        for (var index = 0; index < steps.Steps.Count; index++)
        {
            foreach (var citation in steps.Steps[index].Standards ?? [])
            {
                citations.Add(new Domain.StandardCitation(
                    citation.Reference,
                    MapClaim(citation.Claim),
                    citation.Note,
                    (uint)(index + 1)));
            }
        }

        return citations;
    }

    /// <summary>
    /// Resolves a steps.json channel string against the domain wire vocabulary
    /// (NotificationChannels.Wire) instead of re-hardcoding the strings here.
    /// The validator has already refused unknown channels; Email is the
    /// contract's default.
    /// </summary>
    private static NotificationChannel ChannelFor(string wire) =>
        Enum.GetValues<NotificationChannel>()
            .FirstOrDefault(channel => channel.Wire() == wire, NotificationChannel.Email);

    private static StandardClaim MapClaim(CitationClaim claim) =>
        claim switch
        {
            CitationClaim.Enables => StandardClaim.Enables,
            CitationClaim.ProvidesEvidenceFor => StandardClaim.ProvidesEvidenceFor,
            _ => StandardClaim.Supports,
        };

    private static IngestError MapPort(PortError error) =>
        error is PortError.SlugConflict conflict
            ? new IngestError.SlugConflict(conflict.Slug)
            : new IngestError.Port(error);

    private static string DigestOf(byte[] bytes)
    {
        var hash = SHA256.HashData(bytes);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private async Task AnnounceIngest(
        Article article,
        string revisionId,
        IReadOnlyDictionary<string, string> hashes,
        string at,
        bool superseded)
    {
        var revision = article.Revision(revisionId);
        if (revision is null)
        {
            return;
        }

        DomainEvent? supersededEvent = null;
        if (superseded)
        {
            var entry = article.Audit().LastOrDefault(candidate => candidate.Event == ArticleEventType.Superseded);
            if (entry is not null)
            {
                supersededEvent = EventAnnouncer.StatusChanged(DomainEventTypes.Superseded, article, entry);
            }
        }

        await _events.Announce(
            supersededEvent,
            EventAnnouncer.Ingested(article, revision, hashes, at));
    }
}

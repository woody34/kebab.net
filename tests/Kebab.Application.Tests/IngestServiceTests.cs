using System.Text.Json;
using Kebab.Application;
using Kebab.Contract;
using Kebab.Domain;
using Kebab.Infrastructure.Assets;
using Kebab.Infrastructure.Memory;

namespace Kebab.Application.Tests;

public sealed class IngestServiceTests
{
    [Fact]
    public async Task Ingest_creates_an_article_and_opens_a_review()
    {
        var articles = new InMemoryArticleRepository();
        var reviews = new InMemoryReviewRepository();
        var assets = new InMemoryAssetStore();
        var service = new IngestService(articles, reviews, assets, new NullEventPublisher());
        var steps = StepsValidator.Validate(JsonDocument.Parse(
            """
            {
              "title": "Reporting an Incident",
              "audience": "Facility staff",
              "slug": "reporting-an-incident",
              "category": "incident-reporting",
              "version": "1.0",
              "lastReviewed": "2026-06-25",
              "overview": "How to file.",
              "sourceRunId": "run-1",
              "steps": [{ "label": "Open", "screenshotFilename": "01.png" }]
            }
            """).RootElement.Clone());

        var first = await service.Ingest(new IngestRequest(steps, new Dictionary<string, byte[]> { ["01.png"] = [1, 2, 3] }));
        Assert.True(first.IsOk);
        Assert.True(first.Value!.Created);

        var replay = await service.Ingest(new IngestRequest(steps, new Dictionary<string, byte[]> { ["01.png"] = [1, 2, 3] }));
        Assert.True(replay.IsOk);
        Assert.True(replay.Value!.Deduped);
        Assert.Equal(first.Value.RevisionId, replay.Value.RevisionId);
    }

    [Fact]
    public async Task Ingest_refuses_missing_assets_before_writing()
    {
        var articles = new InMemoryArticleRepository();
        var service = new IngestService(articles, new InMemoryReviewRepository(), new InMemoryAssetStore(), new NullEventPublisher());
        var steps = StepsValidator.Validate(JsonDocument.Parse(
            """
            {
              "title": "Reporting an Incident",
              "audience": "Facility staff",
              "slug": "missing-assets",
              "category": "incident-reporting",
              "version": "1.0",
              "lastReviewed": "2026-06-25",
              "overview": "How to file.",
              "steps": [{ "label": "Open", "screenshotFilename": "01.png" }]
            }
            """).RootElement.Clone());

        var outcome = await service.Ingest(new IngestRequest(steps, new Dictionary<string, byte[]> { ["other.png"] = [1] }));
        Assert.IsType<IngestError.AssetsMissing>(outcome.Error);
        Assert.Null((await articles.FindBySlug("missing-assets")).Value);

        var zipMissing = await service.Ingest(new IngestRequest(steps, new Dictionary<string, byte[]>(), RequireReferencedAssets: true));
        Assert.IsType<IngestError.AssetsMissing>(zipMissing.Error);
        Assert.Null((await articles.FindBySlug("missing-assets")).Value);
    }
}

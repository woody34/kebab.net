using System.Net;
using Kebab.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace Kebab.Api.Tests;

/// <summary>
/// F03. The media route checked only that a key was path-safe and the object
/// was there, so anyone holding a URL got the bytes: draft screenshots written
/// during ingest, media of archived articles, and anything shared before
/// access was taken away.
/// </summary>
public sealed class MediaAccessTests(KebabWebFactory factory) : IClassFixture<KebabWebFactory>
{
    [Fact]
    public async Task Article_media_is_refused_to_an_anonymous_caller()
    {
        var store = factory.Services.GetRequiredService<IAssetStore>();
        Assert.True((await store.Put("secret-article/rev-1/shot.png", [137, 80, 78, 71])).IsOk);

        // 404 rather than 401: whether an object exists is itself something an
        // anonymous caller should not be able to measure.
        var anonymous = await factory.CreateClient().GetAsync("/assets/secret-article/rev-1/shot.png");
        Assert.Equal(HttpStatusCode.NotFound, anonymous.StatusCode);
    }

    [Fact]
    public async Task Branding_stays_public_so_the_signed_out_login_page_still_renders()
    {
        var store = factory.Services.GetRequiredService<IAssetStore>();
        Assert.True((await store.Put("branding/mark.png", [137, 80, 78, 71])).IsOk);

        var response = await factory.CreateClient().GetAsync("/assets/branding/mark.png");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        // Public, but revalidated: an operator replaces the logo under a name
        // that does not change.
        Assert.True(response.Headers.CacheControl?.Public);
        Assert.True(response.Headers.CacheControl?.NoCache);
    }

    [Fact]
    public async Task A_signed_in_reader_still_loads_a_published_article_image()
    {
        var (slug, revisionId) = await Published("reader-can-see");
        var store = factory.Services.GetRequiredService<IAssetStore>();
        Assert.True((await store.Put($"{slug}/{revisionId}/shot.png", [137, 80, 78, 71])).IsOk);

        var response = await (await factory.CreateReaderClient())
            .GetAsync($"/assets/{slug}/{revisionId}/shot.png");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        // Never in a shared cache: the bytes would outlive the access.
        Assert.True(response.Headers.CacheControl?.Private);
    }

    [Fact]
    public async Task Media_of_a_revision_a_reader_may_not_see_is_refused()
    {
        var (slug, revisionId) = await InReview("reader-cannot-see");
        var store = factory.Services.GetRequiredService<IAssetStore>();
        Assert.True((await store.Put($"{slug}/{revisionId}/draft.png", [137, 80, 78, 71])).IsOk);

        // Ingest writes media while a revision is being composed, so this is
        // reachable the moment it is stored. A reader may not read the article
        // in this state, so they may not read its screenshots either.
        var reader = await factory.CreateReaderClient();
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await reader.GetAsync($"/assets/{slug}/{revisionId}/draft.png")).StatusCode);

        // Someone who can see the review can see what it contains.
        var reviewer = await factory.CreateSignedInClient("rae@kebab.local", "reviewer");
        Assert.Equal(
            HttpStatusCode.OK,
            (await reviewer.GetAsync($"/assets/{slug}/{revisionId}/draft.png")).StatusCode);
    }

    [Fact]
    public async Task Media_of_an_article_that_does_not_exist_is_refused_to_everyone()
    {
        var store = factory.Services.GetRequiredService<IAssetStore>();
        Assert.True((await store.Put("no-such-article/rev-1/orphan.png", [137, 80, 78, 71])).IsOk);

        // Nothing owns the key, so there is nothing to authorize it against.
        var reader = await factory.CreateReaderClient();
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await reader.GetAsync("/assets/no-such-article/rev-1/orphan.png")).StatusCode);
    }

    private async Task<(string Slug, string RevisionId)> InReview(string slug)
    {
        var articles = factory.Services.GetRequiredService<IArticleRepository>();
        var article = new Article(Guid.NewGuid().ToString(), slug, "audits", "Audit");
        Assert.True((await articles.Create(article)).IsOk);
        var stored = (await articles.FindById(article.Id)).Value!;
        var revisionId = Guid.NewGuid().ToString();
        Assert.True(stored.AddRevision(Revision(revisionId), Pipeline).IsOk);
        Assert.True((await articles.Update(stored)).IsOk);
        return (slug, revisionId);
    }

    private async Task<(string Slug, string RevisionId)> Published(string slug)
    {
        var (_, revisionId) = await InReview(slug);
        var articles = factory.Services.GetRequiredService<IArticleRepository>();
        var stored = (await articles.FindBySlug(slug)).Value!;
        Assert.True(stored.Transition(revisionId, ArticleStatus.Approved, Pipeline).IsOk);
        Assert.True(stored.Transition(revisionId, ArticleStatus.Published, Pipeline).IsOk);
        Assert.True((await articles.Update(stored)).IsOk);
        return (slug, revisionId);
    }

    private static readonly Actor Pipeline = new("docs-pipeline", "Docs pipeline", [Role.Admin]);

    private static NewRevision Revision(string id) =>
        new(id, "# Audit", "run-1", null, [], [], [], [], [], "2026-01-01T00:00:00.000Z", "docs-pipeline");
}

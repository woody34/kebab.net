using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Kebab.Api.Tests;

public sealed class ControlHttpTests : IClassFixture<KebabWebFactory>
{
    private readonly KebabWebFactory _factory;

    public ControlHttpTests(KebabWebFactory factory) => _factory = factory;

    [Fact]
    public async Task Root_can_override_knowledge_base_copy_and_readers_see_the_defaults_until_then()
    {
        var anonymous = _factory.CreateClient();
        var before = await anonymous.GetFromJsonAsync<JsonElement>("/config.json");
        Assert.Equal(BrandingDefaults.KnowledgeBaseTitle, before.GetProperty("knowledgeBaseTitle").GetString());
        Assert.True(before.GetProperty("showSaved").GetBoolean());

        var reader = _factory.CreateClient("dev-reader");
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync("/api/control/appearance")).StatusCode);

        var root = _factory.CreateClient("dev-root");
        var saved = await root.PatchAsMergeAsync("/api/control/appearance", new
        {
            companyName = "Northwind",
            knowledgeBaseTitle = "How we work",
            knowledgeBaseLede = "Internal runbooks.",
            knowledgeBaseNavTitle = "Guides",
            showSaved = false,
        });
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);

        var after = await anonymous.GetFromJsonAsync<JsonElement>("/config.json");
        Assert.Equal("Northwind", after.GetProperty("companyName").GetString());
        Assert.Equal("How we work", after.GetProperty("knowledgeBaseTitle").GetString());
        Assert.Equal("Guides", after.GetProperty("knowledgeBaseNavTitle").GetString());
        Assert.False(after.GetProperty("showSaved").GetBoolean());
        Assert.True(after.GetProperty("showSearch").GetBoolean());
    }

    [Fact]
    public async Task Clearing_an_override_restores_the_compiled_default()
    {
        var root = _factory.CreateClient("dev-root");
        Assert.Equal(HttpStatusCode.OK, (await root.PatchAsMergeAsync("/api/control/appearance", new
        {
            knowledgeBaseTitle = "Temporary",
        })).StatusCode);

        var cleared = await root.PatchAsMergeAsync("/api/control/appearance", new
        {
            knowledgeBaseTitle = "",
        });
        Assert.Equal(HttpStatusCode.OK, cleared.StatusCode);
        var config = await root.GetFromJsonAsync<JsonElement>("/config.json");
        Assert.Equal(BrandingDefaults.KnowledgeBaseTitle, config.GetProperty("knowledgeBaseTitle").GetString());
    }

    [Fact]
    public async Task An_appearance_patch_leaves_the_overrides_it_does_not_name()
    {
        var root = _factory.CreateClient("dev-root");
        Assert.Equal(HttpStatusCode.OK, (await root.PatchAsMergeAsync("/api/control/appearance", new
        {
            reviewTitle = "Approvals",
            showStale = false,
        })).StatusCode);

        // A different tab of the Control page, saving what it owns. Under a
        // whole-record write this reverted the two above to their defaults.
        Assert.Equal(HttpStatusCode.OK, (await root.PatchAsMergeAsync("/api/control/appearance", new
        {
            feedbackTitle = "Reader notes",
        })).StatusCode);

        var config = await root.GetFromJsonAsync<JsonElement>("/config.json");
        Assert.Equal("Approvals", config.GetProperty("reviewTitle").GetString());
        Assert.Equal("Reader notes", config.GetProperty("feedbackTitle").GetString());
        Assert.False(config.GetProperty("showStale").GetBoolean());

        // Null is how an override is given back to the compiled default.
        Assert.Equal(HttpStatusCode.OK, (await root.PatchAsMergeAsync("/api/control/appearance", new
        {
            reviewTitle = (string?)null,
        })).StatusCode);
        var restored = await root.GetFromJsonAsync<JsonElement>("/config.json");
        Assert.Equal(BrandingDefaults.ReviewTitle, restored.GetProperty("reviewTitle").GetString());
        Assert.Equal("Reader notes", restored.GetProperty("feedbackTitle").GetString());

        // Patches accumulate where a replace used to wipe the record, so a
        // test that shares the fixture has to put back what it set.
        Assert.Equal(HttpStatusCode.OK, (await root.PatchAsMergeAsync("/api/control/appearance", new
        {
            feedbackTitle = (string?)null,
            showStale = (bool?)null,
        })).StatusCode);
    }

    [Fact]
    public async Task Root_can_store_a_logo_in_the_object_plugin()
    {
        var root = _factory.CreateClient("dev-root");
        using var content = new MultipartFormDataContent();
        var png = new ByteArrayContent([137, 80, 78, 71, 13, 10, 26, 10]);
        png.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/png");
        content.Add(png, "logo", "mark.png");
        var uploaded = await root.PostAsync("/api/control/logo", content);
        Assert.Equal(HttpStatusCode.OK, uploaded.StatusCode);
        var config = await root.GetFromJsonAsync<JsonElement>("/config.json");
        Assert.False(string.IsNullOrWhiteSpace(config.GetProperty("logoUrl").GetString()));
    }

    [Fact]
    public async Task A_scripted_svg_logo_is_refused()
    {
        var root = _factory.CreateClient("dev-root");
        using var content = new MultipartFormDataContent();
        var svg = new ByteArrayContent(
            """<svg xmlns="http://www.w3.org/2000/svg"><script>alert(1)</script></svg>"""u8.ToArray());
        svg.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/svg+xml");
        content.Add(svg, "logo", "mark.svg");
        var uploaded = await root.PostAsync("/api/control/logo", content);
        Assert.Equal(HttpStatusCode.BadRequest, uploaded.StatusCode);
        var body = await uploaded.Content.ReadAsStringAsync();
        Assert.Contains("contents do not match the file type", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_plain_svg_logo_is_stored()
    {
        var root = _factory.CreateClient("dev-root");
        using var content = new MultipartFormDataContent();
        var svg = new ByteArrayContent(
            """<svg xmlns="http://www.w3.org/2000/svg" width="1" height="1"></svg>"""u8.ToArray());
        svg.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/svg+xml");
        content.Add(svg, "logo", "mark.svg");
        var uploaded = await root.PostAsync("/api/control/logo", content);
        Assert.Equal(HttpStatusCode.OK, uploaded.StatusCode);
    }
}

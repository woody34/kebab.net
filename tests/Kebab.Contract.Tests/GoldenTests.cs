using System.Text.Json;
using Kebab.Contract;

namespace Kebab.Contract.Tests;

public sealed class GoldenTests
{
    private static string FixturePath(string name, string extension)
    {
        var root = AppContext.BaseDirectory;
        var folder = extension == "json" ? "fixtures" : "goldens";
        var candidates = new[]
        {
            Path.Combine(root, folder, $"{name}.{extension}"),
            Path.GetFullPath(Path.Combine(root, "..", "..", "..", folder, $"{name}.{extension}")),
        };
        return candidates.First(File.Exists);
    }

    private static string Rendered(string name)
    {
        var raw = File.ReadAllText(FixturePath(name, "json"));
        var capture = JsonDocument.Parse(raw).RootElement.Clone();
        var article = StepsValidator.Validate(capture);
        var (urls, options) = OptionsFor(name);
        return ArticleBodyBuilder.Build(article, urls, options);
    }

    private static (Dictionary<string, string> Urls, BuildArticleOptions Options) OptionsFor(string name)
    {
        if (name != "narrated-video")
        {
            return ([], new BuildArticleOptions());
        }

        return (
            new Dictionary<string, string>
            {
                ["closing-the-loop.mp4"] = "https://signed.example.test/closing-the-loop.mp4",
                ["closing-the-loop.vtt"] = "https://signed.example.test/closing-the-loop.vtt",
            },
            new BuildArticleOptions(VideoBasePath: "https://assets.example.test/video"));
    }

    private static void AssertMatchesGolden(string name)
    {
        var golden = File.ReadAllText(FixturePath(name, "md"));
        Assert.Equal(golden, Rendered(name));
    }

    [Fact]
    public void Golden_plain_article_matches_clio() => AssertMatchesGolden("plain");

    [Fact]
    public void Golden_video_chapters_article_matches_clio() => AssertMatchesGolden("video-chapters");

    [Fact]
    public void Golden_narrated_video_article_matches_clio() => AssertMatchesGolden("narrated-video");

    [Fact]
    public void Golden_notifications_article_matches_clio() => AssertMatchesGolden("notifications");

    [Fact]
    public void Golden_standards_article_matches_clio() => AssertMatchesGolden("standards");

    [Fact]
    public void Golden_body_ends_with_exactly_one_trailing_newline()
    {
        var body = Rendered("plain");
        Assert.EndsWith("\n", body);
        Assert.False(body.EndsWith("\n\n", StringComparison.Ordinal));
    }

    [Fact]
    public void Golden_body_does_not_depend_on_asset_url_insertion_order()
    {
        var raw = File.ReadAllText(FixturePath("narrated-video", "json"));
        var article = StepsValidator.Validate(JsonDocument.Parse(raw).RootElement.Clone());
        var options = new BuildArticleOptions(VideoBasePath: "https://assets.example.test/video");
        var forward = new Dictionary<string, string>
        {
            ["closing-the-loop.mp4"] = "https://signed.example.test/closing-the-loop.mp4",
            ["closing-the-loop.vtt"] = "https://signed.example.test/closing-the-loop.vtt",
        };
        var reversed = new Dictionary<string, string>
        {
            ["closing-the-loop.vtt"] = "https://signed.example.test/closing-the-loop.vtt",
            ["closing-the-loop.mp4"] = "https://signed.example.test/closing-the-loop.mp4",
        };

        Assert.Equal(
            ArticleBodyBuilder.Build(article, forward, options),
            ArticleBodyBuilder.Build(article, reversed, options));
    }

    [Fact]
    public void Golden_body_never_renders_the_authored_version_or_review_date()
    {
        var body = Rendered("plain");
        Assert.DoesNotContain("1.0", body, StringComparison.Ordinal);
        Assert.DoesNotContain("2026-06-25", body, StringComparison.Ordinal);
    }
}

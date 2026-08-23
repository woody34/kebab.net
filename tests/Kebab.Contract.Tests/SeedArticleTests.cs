using System.Text.Json;
using Kebab.Contract;

namespace Kebab.Contract.Tests;

public sealed class SeedArticleTests
{
    private static readonly string[] GettingStartedSlugs =
    [
        "access-the-knowledge-base",
        "complete-a-review",
        "configure-your-profile",
    ];

    public static TheoryData<string> SeedArticlePaths()
    {
        var data = new TheoryData<string>();
        foreach (var path in Directory.EnumerateFiles(
                     ArticlesDirectory(),
                     "*.json",
                     SearchOption.AllDirectories).OrderBy(path => path, StringComparer.Ordinal))
        {
            data.Add(path);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(SeedArticlePaths))]
    public void Seed_article_matches_the_steps_contract(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var article = StepsValidator.Validate(document.RootElement.Clone());
        Assert.False(string.IsNullOrWhiteSpace(article.Title));
        Assert.NotEmpty(article.Steps);
    }

    [Fact]
    public void Published_seed_includes_getting_started_how_tos()
    {
        var published = Directory.EnumerateFiles(
                Path.Combine(ArticlesDirectory(), "published"),
                "*.json")
            .Select(path =>
            {
                using var document = JsonDocument.Parse(File.ReadAllText(path));
                return document.RootElement.GetProperty("slug").GetString();
            })
            .ToHashSet(StringComparer.Ordinal);

        foreach (var slug in GettingStartedSlugs)
        {
            Assert.Contains(slug, published);
        }
    }

    [Fact]
    public void Getting_started_how_tos_share_a_reader_facing_category()
    {
        foreach (var slug in GettingStartedSlugs)
        {
            var path = Path.Combine(ArticlesDirectory(), "published", $"{slug}.json");
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            var article = StepsValidator.Validate(document.RootElement.Clone());
            Assert.Equal("Getting Started", article.Category);
        }
    }

    private static string ArticlesDirectory()
    {
        var copied = Path.Combine(AppContext.BaseDirectory, "seed-articles");
        if (Directory.Exists(copied))
        {
            return copied;
        }

        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "scripts", "articles");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new DirectoryNotFoundException(
            "Could not find seed articles. Expected scripts/articles next to the kebab project, or seed-articles in the test output directory.");
    }
}

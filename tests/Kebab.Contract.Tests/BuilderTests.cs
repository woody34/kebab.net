using Kebab.Contract;

namespace Kebab.Contract.Tests;

public sealed class BuilderTests
{
    private static ArticleStepsJson ArticleWith(params ArticleStep[] steps) =>
        new(
            Title: "Reporting an Incident",
            Audience: "Facility staff",
            Slug: "reporting-an-incident",
            Category: "incident-reporting",
            FeatureFlag: null,
            Tags: null,
            Version: "1.0",
            LastReviewed: "2026-06-25",
            Overview: "How to file an incident report.",
            Prerequisites: null,
            ComplianceNote: null,
            WhatsNext: null,
            SourceRunId: null,
            Video: null,
            RelatedSlugs: null,
            Standards: null,
            Steps: steps);

    private static ArticleStep StepWith(
        string screenshotFilename = "01-list.png",
        IReadOnlyList<StepNotification>? notifications = null) =>
        new(
            Id: null,
            Label: "Open the list",
            ScreenshotFilename: screenshotFilename,
            Caption: null,
            Narration: null,
            ComplianceNote: null,
            StartMs: null,
            Notifications: notifications,
            Standards: null);

    [Fact]
    public void Flattens_newlines_so_a_notification_row_stays_on_one_table_line()
    {
        var notification = new StepNotification(
            "email",
            "documentrequest",
            "Please upload\nyour documents\r\ntoday",
            "the front\ndesk team",
            "01-1-email.json");
        var body = ArticleBodyBuilder.Build(
            ArticleWith(StepWith(notifications: [notification])),
            new Dictionary<string, string>());

        Assert.Contains(
            "| 1 | Email | Please upload your documents today | the front desk team |",
            body,
            StringComparison.Ordinal);
        Assert.DoesNotContain("Please upload\nyour documents", body, StringComparison.Ordinal);
    }

    [Fact]
    public void Encodes_a_non_bmp_character_as_its_full_utf8_percent_escape()
    {
        var body = ArticleBodyBuilder.Build(
            ArticleWith(StepWith(screenshotFilename: "smile\U0001F642.png")),
            new Dictionary<string, string>());

        Assert.Contains("smile%F0%9F%99%82.png", body, StringComparison.Ordinal);
    }
}

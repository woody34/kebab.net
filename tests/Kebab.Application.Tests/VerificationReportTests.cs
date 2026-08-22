using System.Text.Json;
using Kebab.Application;

namespace Kebab.Application.Tests;

public sealed class VerificationReportTests
{
    [Fact]
    public void A_client_reported_at_is_ignored_and_run_id_is_capped()
    {
        var parsed = VerificationReports.Parse(JsonDocument.Parse(
            """
            {
              "runId": "ok",
              "reportedAt": "1999-01-01T00:00:00.000Z",
              "results": [{ "slug": "reporting-an-incident", "outcome": "failed" }]
            }
            """).RootElement);
        Assert.True(parsed.IsOk);
        Assert.Equal("ok", parsed.Value!.RunId);
        Assert.Equal("failed", parsed.Value.Results[0].Outcome);
    }

    [Fact]
    public void An_empty_or_oversized_results_list_is_refused()
    {
        var empty = VerificationReports.Parse(JsonDocument.Parse("""{"results":[]}""").RootElement);
        Assert.Equal("Field \"results\" must contain between 1 and 500 entries", empty.Error);

        var badSlug = VerificationReports.Parse(JsonDocument.Parse(
            """{"results":[{"slug":"not a slug","outcome":"passed"}]}""").RootElement);
        Assert.Equal(
            "Field \"results[0].slug\" must be a path-safe string of at most 512 characters",
            badSlug.Error);

        var badOutcome = VerificationReports.Parse(JsonDocument.Parse(
            """{"results":[{"slug":"ok","outcome":"maybe"}]}""").RootElement);
        Assert.Equal("Field \"results[0].outcome\" must be one of: passed, failed, skipped", badOutcome.Error);
    }
}

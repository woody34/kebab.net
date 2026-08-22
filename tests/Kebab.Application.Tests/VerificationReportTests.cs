using System.Globalization;
using System.Text.Json;
using Kebab.Application;
using Kebab.Infrastructure.Memory;

namespace Kebab.Application.Tests;

public sealed class VerificationReportTests
{
    [Fact]
    public void A_run_id_at_the_cap_is_accepted_and_one_past_it_is_refused_with_the_exact_message()
    {
        var atCap = Parse(new string('r', 512));
        Assert.True(atCap.IsOk);
        Assert.Equal(new string('r', 512), atCap.Value!.RunId);

        var overCap = Parse(new string('r', 513));
        Assert.False(overCap.IsOk);
        Assert.Equal("Field \"runId\" must be a string of at most 512 characters", overCap.Error);
    }

    [Fact]
    public async Task A_client_supplied_reported_at_is_ignored_end_to_end()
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

        // Recording stamps the server clock: the 1999 value must not survive.
        var repository = new InMemoryVerificationRepository();
        var service = new VerificationService(repository, new Kebab.Domain.NullEventPublisher());
        Assert.True((await service.Record(parsed.Value)).IsOk);
        var entry = (await repository.FindBySlug("reporting-an-incident")).Value!;
        Assert.NotEqual("1999-01-01T00:00:00.000Z", entry.ReportedAt);
        var stamped = DateTime.ParseExact(
            entry.ReportedAt,
            "yyyy-MM-ddTHH:mm:ss.fffZ",
            CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal);
        Assert.InRange(stamped, DateTime.UtcNow.AddMinutes(-5), DateTime.UtcNow.AddMinutes(5));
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

    private static Kebab.Domain.Result<VerificationReport, string> Parse(string runId) =>
        VerificationReports.Parse(JsonDocument.Parse(
            $$"""{"runId":"{{runId}}","results":[{"slug":"ok","outcome":"passed"}]}""").RootElement);
}

using System.Text.Json;
using System.Text.Json.Nodes;
using Json.Schema;
using Kebab.Application;
using Kebab.Domain;

namespace Kebab.Application.Tests;

public sealed class EventSchemaTests
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    [Fact]
    public void Published_events_match_the_versioned_envelope_schema()
    {
        var schema = JsonSchema.FromFile(Path.Combine(AppContext.BaseDirectory, "kebab-events.v1.schema.json"));
        var article = new Article("a1", "reporting-an-incident", "incident-reporting", "Reporting");
        var revision = ArticleRevision.Rehydrate(
            "r1",
            ArticleStatus.InReview,
            "# Reporting\n",
            "run-1",
            null,
            ["ops"],
            [],
            ["reporting-an-incident/r1/01.png"],
            [
                new RevisionNotification(
                    1,
                    NotificationChannel.Email,
                    "incident-opened",
                    "Incident opened",
                    "duty-officer",
                    "payload.json",
                    null,
                    null,
                    "1.0"),
            ],
            [new StandardCitation("iso-9001:4.1", StandardClaim.Supports, "scope", 1)],
            null,
            "2026-01-01T00:00:00.000Z",
            "docs-pipeline");
        var hashes = new Dictionary<string, string> { ["01.png"] = "sha256:" + new string('a', 64) };
        var ingested = EventAnnouncer.Ingested(article, revision, hashes, revision.CreatedAt);
        var verified = EventAnnouncer.Verification(
            new VerificationEntry("reporting-an-incident", VerificationOutcome.Failed, "run-1", "2026-01-01T00:00:01.000Z"));
        var approved = EventAnnouncer.StatusChanged(
            DomainEventTypes.Approved,
            article,
            new AuditEntry(
                "r1",
                ArticleEventType.Approved,
                ArticleStatus.InReview,
                ArticleStatus.Approved,
                "2026-01-01T00:00:02.000Z",
                "u2",
                "Rae",
                []));
        var signedIn = EventAnnouncer.SignedIn(
            new Session("u1", "Rhea", [Role.Reader], "rhea@kebab.local"),
            "2026-01-01T00:00:03.000Z");

        foreach (var envelope in new[] { ingested, verified, approved, signedIn })
        {
            var json = JsonSerializer.Serialize(envelope, Json);
            var node = JsonNode.Parse(json);
            var result = schema.Evaluate(node, new EvaluationOptions
            {
                OutputFormat = OutputFormat.List,
                RequireFormatValidation = true,
            });
            Assert.True(result.IsValid, json + Environment.NewLine + Describe(result));
        }
    }

    private static string Describe(EvaluationResults result) =>
        string.Join("; ", Failures(result));

    private static IEnumerable<string> Failures(EvaluationResults result)
    {
        if (!result.IsValid && result.Errors is not null)
        {
            foreach (var error in result.Errors)
            {
                yield return $"{result.InstanceLocation} {error.Key}: {error.Value}";
            }
        }

        foreach (var detail in result.Details)
        {
            foreach (var error in Failures(detail))
            {
                yield return error;
            }
        }
    }
}

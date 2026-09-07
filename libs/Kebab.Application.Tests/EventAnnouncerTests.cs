using Kebab.Application;
using Kebab.Domain;

namespace Kebab.Application.Tests;

public sealed class EventAnnouncerTests
{
    [Fact]
    public void Asset_claims_always_carry_a_sha256_prefixed_digest()
    {
        var article = new Article("a1", "hash-check", "incident-reporting", "Hash check");
        var rawHex = new string('a', 64);
        var revision = ArticleRevision.Rehydrate(
            "r1",
            ArticleStatus.InReview,
            "# Hash check\n",
            "run-1",
            null,
            [],
            [],
            ["hash-check/r1/raw.png", "hash-check/r1/prefixed.png", "hash-check/r1/missing.png"],
            [],
            [],
            null,
            "2026-01-01T00:00:00.000Z",
            "docs-pipeline");
        var hashes = new Dictionary<string, string>
        {
            // Ingest supplies bare hex; a replayed event may carry the prefix.
            ["raw.png"] = rawHex,
            ["prefixed.png"] = $"sha256:{rawHex}",
        };

        var payload = Assert.IsType<RevisionIngestedPayload>(
            EventAnnouncer.Ingested(article, revision, hashes, revision.CreatedAt).Payload);
        var bySuffix = payload.Assets.ToDictionary(claim => claim.Key.Split('/')[^1], claim => claim.Sha256);
        Assert.Equal($"sha256:{rawHex}", bySuffix["raw.png"]);
        Assert.Equal($"sha256:{rawHex}", bySuffix["prefixed.png"]);
        // The schema requires the field, so an unknown digest is an explicit
        // all-zeros sentinel — never a fabricated hash of nothing.
        Assert.Equal("sha256:" + new string('0', 64), bySuffix["missing.png"]);
    }

    [Fact]
    public void Signed_in_payload_carries_email_and_roles_without_credentials()
    {
        var envelope = EventAnnouncer.SignedIn(
            new Session("u1", "Rhea", [Role.Reader], "rhea@kebab.local"),
            "2026-01-01T00:00:00.000Z");

        Assert.Equal(DomainEventTypes.SessionSignedIn, envelope.Type);
        Assert.Equal(DomainEvent.SessionAggregate, envelope.AggregateType);
        Assert.Equal("u1", envelope.AggregateId);
        Assert.Equal("u1", envelope.Actor!.Uid);
        var payload = Assert.IsType<SessionSignedInPayload>(envelope.Payload);
        Assert.Equal("rhea@kebab.local", payload.Email);
        Assert.Equal(["Reader"], payload.Roles);
    }
}

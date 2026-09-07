using System.Text;
using System.Text.Json;
using Kebab.Domain;
using Kebab.Infrastructure.Bus;
using Kebab.Infrastructure.Memory;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Kebab.Api.Tests;

public sealed class LoopbackMessageBusTests
{
    [Fact]
    public async Task Request_reaches_the_reply_handler_and_returns_its_body()
    {
        var bus = new LoopbackMessageBus();
        using var _ = bus.Reply("kebab.data.ping", (payload, _) =>
        {
            Assert.Equal("hi"u8.ToArray(), payload.ToArray());
            return Task.FromResult<ReadOnlyMemory<byte>>("ok"u8.ToArray());
        });

        var reply = await bus.Request("kebab.data.ping", "hi"u8.ToArray());
        Assert.Equal("ok"u8.ToArray(), reply.ToArray());
    }

    [Fact]
    public async Task Request_without_a_handler_fails_closed()
    {
        var bus = new LoopbackMessageBus();
        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => bus.Request("kebab.data.missing", ReadOnlyMemory<byte>.Empty));
        Assert.Contains("kebab.data.missing", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Publish_delivers_to_a_wildcard_subscriber()
    {
        var bus = new LoopbackMessageBus();
        string? seen = null;
        using var _ = bus.Subscribe("kebab.events.>", (subject, payload, _) =>
        {
            seen = subject + ":" + Encoding.UTF8.GetString(payload.Span);
            return Task.CompletedTask;
        });

        await bus.Publish("kebab.events.article.a1", "body"u8.ToArray());
        Assert.Equal("kebab.events.article.a1:body", seen);
    }

    [Fact]
    public void Trailing_wildcard_requires_a_remaining_token()
    {
        Assert.True(LoopbackMessageBus.Matches("kebab.events.>", "kebab.events.article.x"));
        Assert.False(LoopbackMessageBus.Matches("kebab.events.>", "kebab.events."));
        Assert.False(LoopbackMessageBus.Matches("kebab.events.>", "kebab.other.x"));
        Assert.True(LoopbackMessageBus.Matches("kebab.data.ping", "kebab.data.ping"));
    }

    [Fact]
    public async Task Request_reaches_a_wildcard_reply_handler()
    {
        var bus = new LoopbackMessageBus();
        using var _ = bus.Reply("kebab.data.>", (payload, _) =>
            Task.FromResult<ReadOnlyMemory<byte>>("ok"u8.ToArray()));

        var reply = await bus.Request("kebab.data.articles.create", "hi"u8.ToArray());
        Assert.Equal("ok"u8.ToArray(), reply.ToArray());
    }
}

public sealed class BusConformanceTests
{
    [Fact]
    public async Task Memory_consumer_through_bus_clients_matches_direct_memory_semantics()
    {
        var (bus, consumer) = BusHarness.StartMemory();
        using (consumer)
        {
            await RepositoryConformanceTests.ProveArticles(new BusArticleRepository(bus));
            await RepositoryConformanceTests.ProveReviews(new BusReviewRepository(bus));
            await RepositoryConformanceTests.ProvePatches(
                new BusArticleRepository(bus),
                new BusReviewRepository(bus));
            await RepositoryConformanceTests.ProveBookmarks(new BusBookmarkRepository(bus));
            await RepositoryConformanceTests.ProveVerifications(new BusVerificationRepository(bus));
            await RepositoryConformanceTests.ProveSubscriptions(new BusSubscriptionRepository(bus));
            await RepositoryConformanceTests.ProveFeedback(new BusFeedbackRepository(bus));
            await RepositoryConformanceTests.ProveRequests(new BusArticleRequestRepository(bus));
            await RepositoryConformanceTests.ProveInbox(new BusNotificationRepository(bus));
            await RepositoryConformanceTests.ProveProfiles(new BusProfileRepository(bus));
            await RepositoryConformanceTests.ProveHelpfulness(new BusHelpfulnessRepository(bus));
            await RepositoryConformanceTests.ProvePrints(new BusPrintAuditRepository(bus));
        }
    }

    [Fact]
    public async Task Asset_bytes_round_trip_through_the_object_bus()
    {
        var bus = new LoopbackMessageBus();
        using var consumer = new ObjectStoreConsumer(bus, new MemoryObjectStore());
        var store = new BusAssetStore(new BusObjectStore(bus), "/assets");
        var stored = await store.Put("slug/rev-1/01-list.png", [1, 2, 3]);
        Assert.True(stored.IsOk, stored.Error?.Message);
        Assert.Equal("/assets/slug/rev-1/01-list.png", stored.Value);

        var fetched = await store.Get("slug/rev-1/01-list.png");
        Assert.True(fetched.IsOk);
        Assert.Equal(new byte[] { 1, 2, 3 }, fetched.Value);

        var missing = await store.Get("slug/rev-1/absent.png");
        Assert.True(missing.IsOk);
        Assert.Null(missing.Value);

        var refused = await store.Put("../escape.png", [9]);
        Assert.False(refused.IsOk);
    }

    [Fact]
    public async Task Event_publisher_numbers_and_publishes_on_the_aggregate_subject()
    {
        var bus = new LoopbackMessageBus();
        string? subject = null;
        string? json = null;
        using var _ = bus.Subscribe("kebab.events.>", (seen, payload, _) =>
        {
            subject = seen;
            json = Encoding.UTF8.GetString(payload.Span);
            return Task.CompletedTask;
        });

        var publisher = new BusEventPublisher(bus);
        await publisher.Publish(DomainEvent.Record(
            DomainEventTypes.Approved,
            DomainEvent.ArticleAggregate,
            "article.1",
            "2026-01-01T00:00:00.000Z",
            new EventActor("u1", "Rhea"),
            new { ok = true }));

        Assert.Equal("kebab.events.article.article~1", subject);
        using var document = JsonDocument.Parse(json!);
        Assert.Equal(0UL, document.RootElement.GetProperty("sequence").GetUInt64());
        Assert.Equal("article.approved", document.RootElement.GetProperty("type").GetString());
        Assert.Equal("article~1", BusSubjects.Escape("article.1"));
    }

    [Fact]
    public void The_api_binds_bus_clients_not_inner_memory_stores()
    {
        using var factory = new KebabWebFactory();
        Assert.IsType<BusArticleRepository>(factory.Services.GetRequiredService<IArticleRepository>());
        Assert.IsType<BusAssetStore>(factory.Services.GetRequiredService<IAssetStore>());
        Assert.IsType<BusObjectStore>(factory.Services.GetRequiredService<IObjectStore>());
        Assert.IsType<BusAuthClient>(factory.Services.GetRequiredService<IAuthVerifier>());
        Assert.IsType<BusEventPublisher>(factory.Services.GetRequiredService<IEventPublisher>());
        Assert.IsType<LoopbackMessageBus>(factory.Services.GetRequiredService<IMessageBus>());
    }
}

public sealed class NatsBusFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        var settings = KebabWebFactory.HermeticSettings();
        settings["KEBAB_BUS"] = "nats";
        settings["KEBAB_NATS_URL"] = "nats://127.0.0.1:1";
        KebabWebFactory.Harden(builder, settings);
    }
}

public sealed class BusStartupTests
{
    [Fact]
    public void An_unreachable_nats_broker_fails_at_startup()
    {
        using var factory = new NatsBusFactory();
        var error = Assert.ThrowsAny<Exception>(factory.CreateClient);
        Assert.Contains("KEBAB_BUS=nats", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void An_unknown_bus_is_rejected()
    {
        using var factory = new UnknownBusFactory();
        var error = Assert.ThrowsAny<Exception>(factory.CreateClient);
        Assert.Contains("KEBAB_BUS", error.ToString(), StringComparison.OrdinalIgnoreCase);
    }
}

public sealed class UnknownBusFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        var settings = KebabWebFactory.HermeticSettings();
        settings["KEBAB_BUS"] = "not-a-bus";
        KebabWebFactory.Harden(builder, settings);
    }
}

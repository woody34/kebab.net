using System.Text;
using Kebab.Infrastructure.Bus;
using Testcontainers.Nats;

namespace Kebab.Api.Tests;

[CollectionDefinition("nats")]
public sealed class NatsCollection : ICollectionFixture<NatsFixture>;

public sealed class NatsFixture : IAsyncLifetime
{
    private NatsContainer? _container;

    public bool Ready { get; private set; }

    public string? Failure { get; private set; }

    public string Url =>
        $"nats://{_container!.Hostname}:{_container.GetMappedPublicPort(NatsBuilder.NatsClientPort)}";

    public async Task InitializeAsync()
    {
        if (!Docker.Available())
        {
            Failure = "Docker is not available.";
            return;
        }

        try
        {
            _container = new NatsBuilder("nats:2.11-alpine").Build();
            await _container.StartAsync();
            Ready = true;
        }
        catch (Exception error)
        {
            Failure = error.Message;
        }
    }

    public async Task DisposeAsync()
    {
        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
    }
}

[Collection("nats")]
public sealed class NatsMessageBusTests(NatsFixture nats)
{
    [DockerFact]
    public async Task Request_reaches_the_reply_handler_and_returns_its_body()
    {
        Skip.If(!nats.Ready, nats.Failure);
        await using var bus = new NatsMessageBus(nats.Url);
        await bus.StartAsync(CancellationToken.None);
        using var _ = bus.Reply("kebab.data.ping", (payload, _) =>
        {
            Assert.Equal("hi"u8.ToArray(), payload.ToArray());
            return Task.FromResult<ReadOnlyMemory<byte>>("ok"u8.ToArray());
        });

        var reply = await bus.Request("kebab.data.ping", "hi"u8.ToArray());
        Assert.Equal("ok"u8.ToArray(), reply.ToArray());
    }

    [DockerFact]
    public async Task Publish_delivers_to_a_wildcard_subscriber()
    {
        Skip.If(!nats.Ready, nats.Failure);
        await using var bus = new NatsMessageBus(nats.Url);
        await bus.StartAsync(CancellationToken.None);
        var seen = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var _ = bus.Subscribe("kebab.events.>", (subject, payload, _) =>
        {
            seen.TrySetResult(subject + ":" + Encoding.UTF8.GetString(payload.Span));
            return Task.CompletedTask;
        });

        await bus.Publish("kebab.events.article.a1", "body"u8.ToArray());
        var completed = await Task.WhenAny(seen.Task, Task.Delay(TimeSpan.FromSeconds(5)));
        Assert.Same(seen.Task, completed);
        Assert.Equal("kebab.events.article.a1:body", seen.Task.Result);
    }

    [DockerFact]
    public async Task Request_from_one_connection_is_answered_by_a_reply_handler_on_another()
    {
        Skip.If(!nats.Ready, nats.Failure);
        await using var producer = new NatsMessageBus(nats.Url);
        await using var consumer = new NatsMessageBus(nats.Url);
        await producer.StartAsync(CancellationToken.None);
        await consumer.StartAsync(CancellationToken.None);
        using var _ = consumer.Reply("kebab.data.ping", (payload, _) =>
        {
            Assert.Equal("hi"u8.ToArray(), payload.ToArray());
            return Task.FromResult<ReadOnlyMemory<byte>>("ok"u8.ToArray());
        });

        var reply = await producer.Request("kebab.data.ping", "hi"u8.ToArray());
        Assert.Equal("ok"u8.ToArray(), reply.ToArray());
    }

    [DockerFact]
    public async Task Request_without_a_sidecar_names_the_missing_subject()
    {
        Skip.If(!nats.Ready, nats.Failure);
        await using var bus = new NatsMessageBus(nats.Url);
        await bus.StartAsync(CancellationToken.None);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => bus.Request("kebab.data.missing", "hi"u8.ToArray()));
        Assert.Contains("kebab.data.missing", error.Message, StringComparison.Ordinal);
        Assert.Contains("sidecar", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [DockerFact]
    public async Task Memory_consumer_through_nats_matches_direct_memory_semantics()
    {
        Skip.If(!nats.Ready, nats.Failure);
        await using var bus = new NatsMessageBus(nats.Url);
        await bus.StartAsync(CancellationToken.None);
        using var consumer = BusHarness.Bind(bus, BusHarness.MemoryStores());
        await RepositoryConformanceTests.ProveArticles(new BusArticleRepository(bus));
    }
}

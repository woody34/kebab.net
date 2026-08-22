using Kebab.Domain;
using Kebab.Infrastructure.Memory;

namespace Kebab.Application.Tests;

public sealed class MemoryEventPublisherTests
{
    [Fact]
    public async Task Sequence_increments_per_aggregate_and_restarts_per_aggregate_id()
    {
        var publisher = new MemoryEventPublisher();
        await publisher.Publish(Event("article-a"));
        await publisher.Publish(Event("article-a"));
        await publisher.Publish(Event("article-b"));
        await publisher.Publish(Event("article-a"));
        await publisher.Publish(Event("article-b"));

        var published = publisher.Published();
        Assert.Equal(
            [0UL, 1UL, 2UL],
            published.Where(item => item.AggregateId == "article-a").Select(item => item.Sequence).ToArray());
        Assert.Equal(
            [0UL, 1UL],
            published.Where(item => item.AggregateId == "article-b").Select(item => item.Sequence).ToArray());
    }

    [Fact]
    public async Task The_log_is_a_bounded_ring_that_keeps_the_newest_events()
    {
        var publisher = new MemoryEventPublisher();
        var overflow = 8;
        for (var index = 0; index < MemoryEventPublisher.MaxRetainedEvents + overflow; index++)
        {
            await publisher.Publish(Event("ring"));
        }

        var published = publisher.Published();
        Assert.Equal(MemoryEventPublisher.MaxRetainedEvents, published.Count);
        Assert.Equal((ulong)overflow, published[0].Sequence);
        Assert.Equal(
            (ulong)(MemoryEventPublisher.MaxRetainedEvents + overflow - 1),
            published[^1].Sequence);
    }

    private static DomainEvent Event(string aggregateId) =>
        DomainEvent.Record(
            DomainEventTypes.Published,
            DomainEvent.ArticleAggregate,
            aggregateId,
            "2026-01-01T00:00:00.000Z",
            null,
            new { });
}

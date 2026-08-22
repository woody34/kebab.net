using System.Collections.Concurrent;
using Kebab.Domain;

namespace Kebab.Infrastructure.Memory;

/// <summary>
/// In-process event log. Sequence is the aggregate's 0-based ordinal. Delivery
/// is at-least-once from the caller's point of view; consumers must be
/// idempotent on event id.
/// </summary>
public sealed class MemoryEventPublisher : IEventPublisher
{
    private readonly ConcurrentQueue<DomainEvent> _events = new();
    private readonly ConcurrentDictionary<string, ulong> _sequences = new();

    public IReadOnlyList<DomainEvent> Published() => _events.ToArray();

    public Task Publish(DomainEvent envelope)
    {
        var sequence = _sequences.AddOrUpdate(envelope.AggregateId, 0, (_, current) => current + 1);
        _events.Enqueue(envelope.WithSequence(sequence == 0 ? 0 : sequence));
        return Task.CompletedTask;
    }
}

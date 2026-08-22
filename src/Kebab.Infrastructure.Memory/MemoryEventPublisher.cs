using System.Collections.Concurrent;
using Kebab.Domain;

namespace Kebab.Infrastructure.Memory;

/// <summary>
/// In-process event log. Delivery is at-least-once from the caller's point of view;
/// consumers must be idempotent on event id.
/// </summary>
public sealed class MemoryEventPublisher : IEventPublisher
{
    private readonly ConcurrentQueue<DomainEvent> _events = new();

    public IReadOnlyList<DomainEvent> Published() => _events.ToArray();

    public Task Publish(DomainEvent envelope)
    {
        _events.Enqueue(envelope);
        return Task.CompletedTask;
    }
}

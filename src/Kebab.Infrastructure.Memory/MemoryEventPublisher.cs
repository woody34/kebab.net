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
    /// <summary>
    /// Retention cap for the in-process log. This publisher is registered in
    /// every mode, so an unbounded queue would grow for the life of the
    /// process; 1024 comfortably covers what tests and local inspection read
    /// while bounding memory to a few MB of envelopes.
    /// </summary>
    public const int MaxRetainedEvents = 1024;

    private readonly ConcurrentQueue<DomainEvent> _events = new();
    private readonly ConcurrentDictionary<string, ulong> _sequences = new();

    public IReadOnlyList<DomainEvent> Published() => _events.ToArray();

    public Task Publish(DomainEvent envelope)
    {
        // Sequence assignment and enqueue are two steps, so two concurrent
        // publishers can enqueue out of sequence order. Accepted for the
        // in-proc publisher: consumers order by (aggregateId, sequence), not
        // by queue position.
        var sequence = _sequences.AddOrUpdate(envelope.AggregateId, 0, (_, current) => current + 1);
        _events.Enqueue(envelope.WithSequence(sequence));
        while (_events.Count > MaxRetainedEvents && _events.TryDequeue(out _))
        {
            // Bounded ring: drop the oldest envelope beyond the cap.
        }

        return Task.CompletedTask;
    }
}

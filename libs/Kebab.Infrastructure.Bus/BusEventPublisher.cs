using System.Collections.Concurrent;
using Kebab.Domain;

namespace Kebab.Infrastructure.Bus;

/// <summary>
/// Assigns per-aggregate sequences then publishes the envelope on
/// <c>kebab.events.{aggregateType}.{id}</c>. Bytes stay off this subject.
/// </summary>
public sealed class BusEventPublisher(IMessageBus bus) : IEventPublisher
{
    private readonly ConcurrentDictionary<string, ulong> _sequences = new();

    public async Task Publish(DomainEvent envelope)
    {
        var sequence = _sequences.AddOrUpdate(envelope.AggregateId, 0, (_, current) => current + 1);
        var numbered = envelope.WithSequence(sequence);
        await bus.Publish(
            BusSubjects.Event(numbered.AggregateType, numbered.AggregateId),
            BusJson.Serialize(numbered));
    }
}

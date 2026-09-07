using Kebab.Domain;
using Microsoft.Extensions.Hosting;

namespace Kebab.Infrastructure.Bus;

/// <summary>
/// Object-store consumer: replies on <c>kebab.objects.*</c>. Bound on loopback
/// for hermetic tests; compose runs the GCS sidecar instead.
/// </summary>
public sealed class ObjectStoreConsumer : IHostedService, IDisposable
{
    private readonly List<IDisposable> _bindings = [];

    public ObjectStoreConsumer(IMessageBus bus, IObjectStore store)
    {
        lock (_bindings)
        {
            _bindings.Add(BusBinder.Reply<ObjectPutWire, object?>(bus, BusSubjects.ObjectsPut, async (incoming, cancellationToken) =>
            {
                await store.Put(incoming.Key, Convert.FromBase64String(incoming.Bytes), cancellationToken);
                return Result<object?, PortError>.Ok(null);
            }));
            _bindings.Add(BusBinder.Reply<ObjectGetWire, ObjectBody>(bus, BusSubjects.ObjectsGet, async (incoming, cancellationToken) =>
            {
                var stored = await store.Get(incoming.Key, cancellationToken);
                return Result<ObjectBody, PortError>.Ok(
                    new ObjectBody(stored is { } bytes ? Convert.ToBase64String(bytes.Span) : null));
            }));
        }
    }

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken)
    {
        Dispose();
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        IDisposable[] bindings;
        lock (_bindings)
        {
            bindings = [.. _bindings];
            _bindings.Clear();
        }

        foreach (var binding in bindings)
        {
            binding.Dispose();
        }
    }
}

namespace Kebab.Infrastructure.Bus;

/// <summary>
/// Object-store client. Puts and gets travel as base64 JSON on
/// <c>kebab.objects.*</c>, not as bytes on <c>kebab.data.*</c>.
/// </summary>
public sealed class BusObjectStore(IMessageBus bus) : IObjectStore
{
    private readonly BusClient _client = new(bus);

    public async Task Put(string key, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken = default)
    {
        var result = await _client.Ask<object?>(
            BusSubjects.ObjectsPut,
            new ObjectPutWire(key, Convert.ToBase64String(bytes.Span)),
            cancellationToken);
        if (!result.IsOk)
        {
            throw new InvalidOperationException(result.Error!.Message);
        }
    }

    public async Task<ReadOnlyMemory<byte>?> Get(string key, CancellationToken cancellationToken = default)
    {
        var result = await _client.Ask<ObjectBody>(
            BusSubjects.ObjectsGet,
            new ObjectGetWire(key),
            cancellationToken);
        if (!result.IsOk)
        {
            throw new InvalidOperationException(result.Error!.Message);
        }

        if (result.Value?.Bytes is null)
        {
            return null;
        }

        return Convert.FromBase64String(result.Value.Bytes);
    }
}

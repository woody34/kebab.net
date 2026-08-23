using System.Text.Json;
using Kebab.Domain;

namespace Kebab.Infrastructure.Bus;

internal sealed record BusRequest(string RequestId, JsonElement Payload);

internal sealed record BusError(
    string Code,
    string Message,
    string? Slug = null,
    string? AggregateId = null,
    ulong? Expected = null,
    ulong? Actual = null)
{
    public static BusError From(PortError error) => error switch
    {
        PortError.SlugConflict conflict => new("slug_conflict", conflict.Message, Slug: conflict.Slug),
        PortError.SequenceConflict conflict => new(
            "sequence_conflict",
            conflict.Message,
            AggregateId: conflict.AggregateId,
            Expected: conflict.Expected,
            Actual: conflict.Actual),
        PortError.Backend backend => new("backend", backend.Message),
        _ => new("backend", error.Message),
    };

    public PortError ToPortError() => Code switch
    {
        "slug_conflict" => new PortError.SlugConflict(Slug ?? string.Empty),
        "sequence_conflict" => new PortError.SequenceConflict(
            AggregateId ?? string.Empty,
            Expected ?? 0,
            Actual ?? 0),
        _ => new PortError.Backend(Message),
    };
}

internal sealed record BusReply(string RequestId, bool Ok, JsonElement? Body, BusError? Error)
{
    public static byte[] OkBody(string requestId, object? body) =>
        BusJson.Serialize(new BusReply(requestId, true, BusJson.Element(body), null));

    public static byte[] Fail(string requestId, PortError error) =>
        BusJson.Serialize(new BusReply(requestId, false, null, BusError.From(error)));
}

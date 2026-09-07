using System.Text.Json;
using System.Text.Json.Serialization;

namespace Kebab.Infrastructure.Bus;

internal static class BusJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static byte[] Serialize<T>(T value) => JsonSerializer.SerializeToUtf8Bytes(value, Options);

    public static T Deserialize<T>(ReadOnlySpan<byte> utf8) =>
        JsonSerializer.Deserialize<T>(utf8, Options)
        ?? throw new InvalidOperationException($"Bus payload did not deserialize as {typeof(T).Name}.");

    public static JsonElement Element(object? value) =>
        JsonSerializer.SerializeToElement(value, Options);
}

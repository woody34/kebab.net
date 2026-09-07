using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Net.Http.Headers;

namespace Kebab.Api;

/// <summary>
/// One field of a JSON merge patch (RFC 7386): absent from the body means
/// leave the stored value alone, present means take this one, and present as
/// null means clear it.
///
/// That third case is what a PUT cannot express. Once bound, a body that omits
/// a field and a body that clears it look identical, so a PUT has to carry
/// every field — which means a client sending only what the user touched would
/// wipe the rest, and two people editing different fields of the same record
/// overwrite each other. Text.Json invokes a converter only for a property the
/// body actually carries, and that is what tells absent from null here.
/// </summary>
[JsonConverter(typeof(PatchedConverter))]
public readonly record struct Patched<T>(bool IsSet, T? Value)
{
    /// <summary>The patched value, or what is already stored.</summary>
    public T? Or(T? current) => IsSet ? Value : current;

    /// <summary>True when the patch clears a field that may not be empty.</summary>
    public bool Clears() => IsSet && Value is null or string { Length: 0 };
}

/// <summary>Binds <see cref="Patched{T}"/> for whatever T a body declares.</summary>
public sealed class PatchedConverter : JsonConverterFactory
{
    public override bool CanConvert(Type typeToConvert) =>
        typeToConvert.IsGenericType
        && typeToConvert.GetGenericTypeDefinition() == typeof(Patched<>);

    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options) =>
        (JsonConverter)Activator.CreateInstance(
            typeof(Inner<>).MakeGenericType(typeToConvert.GetGenericArguments()[0]))!;

    private sealed class Inner<T> : JsonConverter<Patched<T>>
    {
        public override Patched<T> Read(
            ref Utf8JsonReader reader,
            Type typeToConvert,
            JsonSerializerOptions options) =>
            new(true, JsonSerializer.Deserialize<T>(ref reader, options));

        public override void Write(
            Utf8JsonWriter writer,
            Patched<T> value,
            JsonSerializerOptions options)
        {
            if (value.IsSet)
            {
                JsonSerializer.Serialize(writer, value.Value, options);
            }
            else
            {
                writer.WriteNullValue();
            }
        }
    }
}

/// <summary>
/// Declares that a route reads a JSON merge patch, and refuses anything else
/// with a 415 that says so. A patch sent as plain <c>application/json</c> is
/// refused on purpose: the two formats disagree about what a null means, and
/// guessing would be the difference between clearing a field and leaving it.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class MergePatchBodyAttribute : Attribute, IResourceFilter
{
    public void OnResourceExecuting(ResourceExecutingContext context)
    {
        var declared = context.HttpContext.Request.ContentType;
        if (!string.IsNullOrEmpty(declared)
            && MediaTypeHeaderValue.TryParse(declared, out var parsed)
            && string.Equals(
                parsed.MediaType.Value,
                ApiContract.MergePatch,
                StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        context.Result = new ObjectResult(new ErrorBody(
            string.IsNullOrEmpty(declared)
                ? $"A Content-Type of {ApiContract.MergePatch} is required"
                : $"Content type \"{declared}\" is not accepted here; send {ApiContract.MergePatch}"))
        {
            StatusCode = StatusCodes.Status415UnsupportedMediaType,
        };
    }

    public void OnResourceExecuted(ResourceExecutedContext context)
    {
    }
}

using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Net.Http.Headers;

namespace Kebab.Api;

/// <summary>
/// The request half of the JSON contract: what a route accepts, and what a
/// refusal looks like.
///
/// MVC answers a malformed body with RFC 9457 problem details, which is a
/// different shape from the <c>{"error"}</c> every hand-written failure in this
/// API uses. A client cannot parse both, so the frontend showed its generic
/// "something went wrong" for exactly the failures that had something specific
/// to say. Both framework refusals are translated here instead.
/// </summary>
internal static class ApiContract
{
    /// <summary>The body format for a whole record, bar the media uploads.</summary>
    public const string Json = "application/json";

    /// <summary>
    /// The body format for a partial update. Bound by the stock JSON formatter,
    /// which reads any <c>application/*+json</c>; the type is what says how a
    /// null in the body should be read.
    /// </summary>
    public const string MergePatch = "application/merge-patch+json";

    public static IMvcBuilder AddKebabApiContract(this IMvcBuilder mvc)
    {
        mvc.Services.Configure<ApiBehaviorOptions>(options =>
            options.InvalidModelStateResponseFactory = context =>
                new ObjectResult(new ErrorBody(FirstOffence(context.ModelState)))
                {
                    StatusCode = StatusCodes.Status400BadRequest,
                });

        mvc.AddMvcOptions(options => options.Filters.Add<UnsupportedMediaTypeAsError>());
        return mvc;
    }

    /// <summary>
    /// One message, not a field-keyed dictionary: the client shows a single
    /// line, and the first thing wrong is the thing worth naming. A JSON body
    /// that will not parse at all has no field to blame, hence the fallback.
    /// </summary>
    private static string FirstOffence(ModelStateDictionary state)
    {
        foreach (var (field, entry) in state)
        {
            if (entry.Errors.Count == 0)
            {
                continue;
            }

            var detail = entry.Errors[0].ErrorMessage;
            if (string.IsNullOrEmpty(detail))
            {
                detail = "is not valid";
            }

            return string.IsNullOrEmpty(field)
                ? detail
                : $"Field \"{Camel(field)}\": {detail}";
        }

        return "Malformed request body";
    }

    /// <summary>
    /// Model state keys come back in the CLR's casing; the wire is camelCase,
    /// and naming a field the client never sent would be a false lead.
    /// </summary>
    private static string Camel(string field) =>
        field.Length > 0 && char.IsUpper(field[0])
            ? char.ToLowerInvariant(field[0]) + field[1..]
            : field;

    /// <summary>
    /// A body whose content type no formatter reads never reaches model
    /// binding, so <see cref="ApiBehaviorOptions.InvalidModelStateResponseFactory"/>
    /// never sees it. Runs even when an earlier filter short-circuits, which is
    /// exactly what produces this result.
    /// </summary>
    private sealed class UnsupportedMediaTypeAsError : IAlwaysRunResultFilter
    {
        public void OnResultExecuting(ResultExecutingContext context)
        {
            if (context.Result is not UnsupportedMediaTypeResult)
            {
                return;
            }

            var declared = context.HttpContext.Request.ContentType;
            context.Result = new ObjectResult(new ErrorBody(
                string.IsNullOrEmpty(declared)
                    ? $"A Content-Type of {Json} is required"
                    : $"Content type \"{declared}\" is not accepted here"))
            {
                StatusCode = StatusCodes.Status415UnsupportedMediaType,
            };
        }

        public void OnResultExecuted(ResultExecutedContext context)
        {
        }
    }
}
/// <summary>
/// Declares that a route reads a JSON body, and refuses anything else with a
/// 415 that says so.
///
/// Deliberately not <c>[Consumes]</c>: that attribute is an action constraint,
/// so a request with the wrong content type stops matching the action at all
/// and falls through to the SPA fallback as a 404. A reader who posts XML
/// deserves to be told the format is wrong, not that the route does not exist.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class JsonBodyAttribute : Attribute, IResourceFilter
{
    public void OnResourceExecuting(ResourceExecutingContext context)
    {
        var declared = context.HttpContext.Request.ContentType;
        if (!string.IsNullOrEmpty(declared)
            && MediaTypeHeaderValue.TryParse(declared, out var parsed)
            && string.Equals(parsed.MediaType.Value, ApiContract.Json, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        context.Result = new ObjectResult(new ErrorBody(
            string.IsNullOrEmpty(declared)
                ? $"A Content-Type of {ApiContract.Json} is required"
                : $"Content type \"{declared}\" is not accepted here; send {ApiContract.Json}"))
        {
            StatusCode = StatusCodes.Status415UnsupportedMediaType,
        };
    }

    public void OnResourceExecuted(ResourceExecutedContext context)
    {
    }
}


/// <summary>
/// Bounds for the values inside a body, once the framework has agreed its
/// shape. Model binding proves a field was sent and has the right type; it says
/// nothing about a 20 KB password or a list of five thousand assignees, both of
/// which used to be accepted and passed straight through to storage.
///
/// Each check answers with the first thing wrong, so the client is told one
/// specific thing rather than handed a map to walk.
/// </summary>
internal static class Fields
{
    public static string? TooLong(string field, string? value, int max) =>
        value is not null && value.Length > max
            ? $"Field \"{field}\" must be at most {max} characters"
            : null;

    public static string? TooMany<T>(string field, IReadOnlyCollection<T>? value, int max) =>
        value is not null && value.Count > max
            ? $"Field \"{field}\" must have at most {max} entries"
            : null;

    public static string? NotOneOf(string field, string? value, params string[] allowed) =>
        value is not null && !allowed.Contains(value, StringComparer.Ordinal)
            ? $"Field \"{field}\" must be one of: {string.Join(", ", allowed)}"
            : null;

    /// <summary>
    /// An enum sent as a number binds to whatever integer arrived, defined or
    /// not, and only a range check notices.
    /// </summary>
    public static string? NotDefined<TEnum>(string field, TEnum? value)
        where TEnum : struct, Enum =>
        value is { } present && !Enum.IsDefined(present)
            ? $"Field \"{field}\" is not a known {typeof(TEnum).Name}"
            : null;
}

using System.Net.Http.Json;

namespace Kebab.Api.Tests;

/// <summary>
/// Sends a JSON merge patch. <c>PatchAsJsonAsync</c> labels the body
/// <c>application/json</c>, which the patch routes refuse on purpose: the two
/// formats disagree about what a null means.
/// </summary>
internal static class MergePatchRequests
{
    private const string MergePatch = "application/merge-patch+json";

    public static Task<HttpResponseMessage> PatchAsMergeAsync<T>(
        this HttpClient client,
        string path,
        T body)
    {
        var content = JsonContent.Create(body);
        content.Headers.ContentType = new(MergePatch);
        return client.PatchAsync(path, content);
    }
}

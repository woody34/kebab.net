namespace Kebab.Application;

/// <summary>
/// Filename helpers shared by ingest and event announcement so basename and
/// content-type logic exists exactly once.
/// </summary>
public static class AssetFiles
{
    public static string BasenameOf(string key)
    {
        var slash = key.LastIndexOf('/');
        return slash < 0 ? key : key[(slash + 1)..];
    }

    public static string ContentTypeFor(string filenameOrKey) =>
        Path.GetExtension(filenameOrKey).ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".webp" => "image/webp",
            ".gif" => "image/gif",
            ".svg" => "image/svg+xml",
            ".mp4" => "video/mp4",
            ".webm" => "video/webm",
            ".vtt" => "text/vtt",
            ".json" => "application/json",
            _ => "application/octet-stream",
        };
}

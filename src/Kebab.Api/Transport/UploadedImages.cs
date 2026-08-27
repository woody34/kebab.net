using Kebab.Application;
using Microsoft.AspNetCore.Mvc;

namespace Kebab.Api;

internal enum UploadKind
{
    Photo,
    Logo,
}

internal readonly record struct UploadRead(byte[]? Bytes, string? Extension, IActionResult? Failure);

/// <summary>
/// Shared photo/logo ingest: size, extension, then magic-byte (and SVG
/// script) checks so the stored object matches what the filename claimed.
/// </summary>
internal static class UploadedImages
{
    public static async Task<UploadRead> Read(
        HttpRequest request,
        ControllerBase http,
        UploadKind kind,
        CancellationToken cancellation)
    {
        var noun = kind switch
        {
            UploadKind.Photo => "Photo",
            UploadKind.Logo => "Logo",
            _ => "File",
        };

        if (!request.HasFormContentType)
        {
            return Fail(http, 400, $"{noun} is required");
        }

        var form = await request.ReadFormAsync(cancellation);
        var file = form.Files.Count > 0 ? form.Files[0] : null;
        if (file is null || file.Length == 0)
        {
            return Fail(http, 400, $"{noun} is required");
        }

        if (file.Length > HumanLimits.MaxPhotoBytes)
        {
            return Fail(http, 413, $"{noun} is too large");
        }

        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (!ExtensionAllowed(kind, extension))
        {
            return Fail(
                http,
                400,
                kind == UploadKind.Logo
                    ? "Logo must be png, jpeg, webp, or svg"
                    : "Photo must be png, jpeg, or webp");
        }

        await using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer, cancellation);
        var bytes = buffer.ToArray();
        if (!AssetBytes.MatchesDeclaredType(bytes, extension))
        {
            return Fail(http, 400, $"{noun} contents do not match the file type");
        }

        return new UploadRead(bytes, extension, null);
    }

    private static bool ExtensionAllowed(UploadKind kind, string extension) =>
        kind switch
        {
            UploadKind.Photo => extension is ".png" or ".jpg" or ".jpeg" or ".webp",
            UploadKind.Logo => extension is ".png" or ".jpg" or ".jpeg" or ".webp" or ".svg",
            _ => false,
        };

    private static UploadRead Fail(ControllerBase http, int status, string error) =>
        new(null, null, http.Error(status, error));
}

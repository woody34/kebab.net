using System.IO.Compression;
using System.Text.Json;

namespace Kebab.Api;

public static class IngestLimits
{
    public const long MaxRequestBytes = 100L * 1024 * 1024;
    public const int MaxEntries = 512;
    public const long MaxEntryBytes = 64L * 1024 * 1024;
    public const long MaxTotalBytes = 256L * 1024 * 1024;
    public const long MaxVerificationBytes = 5L * 1024 * 1024;
}

public sealed class ZipCapture
{
    public required JsonElement Steps { get; init; }
    public required Dictionary<string, byte[]> Assets { get; init; }

    public static (ZipCapture? Capture, string? Error, int Status) Open(byte[] bytes)
    {
        // Buffered bytes are inherent to zip parsing: the central directory
        // sits at the end of the archive, so ZipArchive needs a seekable
        // stream. The request-level cap has already bounded what reaches here.
        using var stream = new MemoryStream(bytes);
        ZipArchive archive;
        try
        {
            archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        }
        catch
        {
            return (null, "Request body must be a valid steps.json or zip package", 400);
        }

        using (archive)
        {
            if (archive.Entries.Count > IngestLimits.MaxEntries)
            {
                return (null, $"Zip has too many entries: {archive.Entries.Count} > {IngestLimits.MaxEntries}", 413);
            }

            // Cheap fast-fail on the declared sizes where the headers are
            // honest; the real enforcement happens again during inflation
            // below, because declared sizes cannot be trusted.
            long declaredTotal = 0;
            foreach (var entry in archive.Entries)
            {
                if (entry.Length > IngestLimits.MaxEntryBytes)
                {
                    return (null, $"{BasenameOf(entry)} is too large: {entry.Length} > {IngestLimits.MaxEntryBytes} bytes", 413);
                }

                declaredTotal += entry.Length;
            }

            if (declaredTotal > IngestLimits.MaxTotalBytes)
            {
                return (null, $"Zip is too large: {declaredTotal} > {IngestLimits.MaxTotalBytes} bytes", 413);
            }

            ZipArchiveEntry? stepsEntry = null;
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in archive.Entries)
            {
                if (string.IsNullOrEmpty(entry.Name))
                {
                    continue;
                }

                var basename = BasenameOf(entry);
                if (basename == "steps.json")
                {
                    stepsEntry = entry;
                    continue;
                }

                if (!names.Add(basename))
                {
                    return (null, $"Zip contains duplicate basename \"{basename}\"", 400);
                }
            }

            if (stepsEntry is null)
            {
                return (null, "Zip ingest is missing steps.json", 400);
            }

            long inflatedTotal = 0;
            var inflatedSteps = Inflate(stepsEntry, ref inflatedTotal);
            if (inflatedSteps.Error is not null)
            {
                return (null, inflatedSteps.Error, inflatedSteps.Status);
            }

            JsonElement steps;
            try
            {
                using var document = JsonDocument.Parse(inflatedSteps.Data!);
                steps = document.RootElement.Clone();
            }
            catch
            {
                return (null, "Request body must be a valid steps.json or zip package", 400);
            }

            var assets = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (var entry in archive.Entries)
            {
                if (string.IsNullOrEmpty(entry.Name) || entry == stepsEntry)
                {
                    continue;
                }

                var basename = BasenameOf(entry);
                if (basename == "steps.json")
                {
                    continue;
                }

                var inflated = Inflate(entry, ref inflatedTotal);
                if (inflated.Error is not null)
                {
                    return (null, inflated.Error, inflated.Status);
                }

                assets[basename] = inflated.Data!;
            }

            return (new ZipCapture { Steps = steps, Assets = assets }, null, 200);
        }
    }

    /// <summary>
    /// Inflates one entry while enforcing the per-entry and running-total caps
    /// DURING the copy: a crafted archive whose headers under-declare its
    /// content is aborted at the limit instead of being buffered whole.
    /// </summary>
    private static (byte[]? Data, string? Error, int Status) Inflate(ZipArchiveEntry entry, ref long inflatedTotal)
    {
        using var source = entry.Open();
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        long copied = 0;
        int read;
        while ((read = source.Read(chunk, 0, chunk.Length)) > 0)
        {
            copied += read;
            if (copied > IngestLimits.MaxEntryBytes)
            {
                return (null, $"{BasenameOf(entry)} is too large: {copied} > {IngestLimits.MaxEntryBytes} bytes", 413);
            }

            if (inflatedTotal + copied > IngestLimits.MaxTotalBytes)
            {
                return (null, $"Zip is too large: {inflatedTotal + copied} > {IngestLimits.MaxTotalBytes} bytes", 413);
            }

            buffer.Write(chunk, 0, read);
        }

        inflatedTotal += copied;
        return (buffer.ToArray(), null, 200);
    }

    private static string BasenameOf(ZipArchiveEntry entry) =>
        string.IsNullOrEmpty(entry.Name)
            ? entry.FullName
            : Path.GetFileName(entry.FullName.Replace('\\', '/'));
}

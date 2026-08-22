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

            ZipArchiveEntry? stepsEntry = null;
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in archive.Entries)
            {
                if (string.IsNullOrEmpty(entry.Name))
                {
                    continue;
                }

                var basename = Path.GetFileName(entry.FullName.Replace('\\', '/'));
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

            if (stepsEntry.Length > IngestLimits.MaxEntryBytes)
            {
                return (null, $"steps.json is too large: {stepsEntry.Length} > {IngestLimits.MaxEntryBytes} bytes", 413);
            }

            var declaredTotal = archive.Entries.Sum(entry => entry.Length);
            if (declaredTotal > IngestLimits.MaxTotalBytes)
            {
                return (null, $"Zip is too large: {declaredTotal} > {IngestLimits.MaxTotalBytes} bytes", 413);
            }

            foreach (var entry in archive.Entries)
            {
                if (entry.Length > IngestLimits.MaxEntryBytes)
                {
                    return (null, $"{Path.GetFileName(entry.FullName)} is too large: {entry.Length} > {IngestLimits.MaxEntryBytes} bytes", 413);
                }
            }

            JsonElement steps;
            try
            {
                using var stepsStream = stepsEntry.Open();
                using var document = JsonDocument.Parse(stepsStream);
                steps = document.RootElement.Clone();
            }
            catch
            {
                return (null, "Request body must be a valid steps.json or zip package", 400);
            }

            var assets = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            long inflated = 0;
            foreach (var entry in archive.Entries)
            {
                if (string.IsNullOrEmpty(entry.Name))
                {
                    continue;
                }

                var basename = Path.GetFileName(entry.FullName.Replace('\\', '/'));
                if (basename == "steps.json")
                {
                    continue;
                }

                using var entryStream = entry.Open();
                using var buffer = new MemoryStream();
                entryStream.CopyTo(buffer);
                if (buffer.Length > IngestLimits.MaxEntryBytes)
                {
                    return (null, $"{basename} is too large: {buffer.Length} > {IngestLimits.MaxEntryBytes} bytes", 413);
                }

                inflated += buffer.Length;
                if (inflated > IngestLimits.MaxTotalBytes)
                {
                    return (null, $"Zip is too large: {inflated} > {IngestLimits.MaxTotalBytes} bytes", 413);
                }

                assets[basename] = buffer.ToArray();
            }

            return (new ZipCapture { Steps = steps, Assets = assets }, null, 200);
        }
    }
}

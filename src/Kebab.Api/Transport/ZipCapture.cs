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
        var declared = PeekDeclaredSizes(bytes);
        if (declared is not null)
        {
            return (null, declared, 413);
        }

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

            var declaredTotal = archive.Entries.Sum(entry => entry.Length);
            if (declaredTotal > IngestLimits.MaxTotalBytes)
            {
                return (null, $"Zip is too large: {declaredTotal} > {IngestLimits.MaxTotalBytes} bytes", 413);
            }

            foreach (var entry in archive.Entries)
            {
                if (entry.Length > IngestLimits.MaxEntryBytes)
                {
                    var name = string.IsNullOrEmpty(entry.Name)
                        ? entry.FullName
                        : Path.GetFileName(entry.FullName.Replace('\\', '/'));
                    return (null, $"{name} is too large: {entry.Length} > {IngestLimits.MaxEntryBytes} bytes", 413);
                }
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

    /// <summary>
    /// Reads local-file uncompressed sizes from the zip bytes so a zip bomb is
    /// refused before ZipArchive inflates any entry.
    /// </summary>
    private static string? PeekDeclaredSizes(byte[] bytes)
    {
        var offset = 0;
        var entries = 0;
        long total = 0;
        while (offset + 30 <= bytes.Length && BitConverter.ToUInt32(bytes, offset) == 0x04034b50)
        {
            var compressed = BitConverter.ToUInt32(bytes, offset + 18);
            var uncompressed = BitConverter.ToUInt32(bytes, offset + 22);
            var nameLength = BitConverter.ToUInt16(bytes, offset + 26);
            var extraLength = BitConverter.ToUInt16(bytes, offset + 28);
            entries++;
            if (entries > IngestLimits.MaxEntries)
            {
                return $"Zip has too many entries: {entries} > {IngestLimits.MaxEntries}";
            }

            if (uncompressed > IngestLimits.MaxEntryBytes)
            {
                var nameEnd = offset + 30 + nameLength;
                var name = nameEnd <= bytes.Length
                    ? System.Text.Encoding.UTF8.GetString(bytes, offset + 30, nameLength)
                    : "entry";
                return $"{Path.GetFileName(name.Replace('\\', '/'))} is too large: {uncompressed} > {IngestLimits.MaxEntryBytes} bytes";
            }

            total += uncompressed;
            if (total > IngestLimits.MaxTotalBytes)
            {
                return $"Zip is too large: {total} > {IngestLimits.MaxTotalBytes} bytes";
            }

            offset += 30 + nameLength + extraLength + (int)compressed;
        }

        return null;
    }
}

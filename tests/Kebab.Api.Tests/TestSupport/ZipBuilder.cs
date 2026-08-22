using System.IO.Compression;
using System.Text;

namespace Kebab.TestSupport;

/// <summary>The one zip-writing helper for ingest tests.</summary>
public static class ZipBuilder
{
    public static byte[] Zip(params (string Name, byte[] Bytes)[] entries)
    {
        using var zip = new MemoryStream();
        using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, bytes) in entries)
            {
                Write(archive, name, bytes);
            }
        }

        return zip.ToArray();
    }

    public static void Write(ZipArchive archive, string name, byte[] bytes)
    {
        var entry = archive.CreateEntry(name);
        using var stream = entry.Open();
        stream.Write(bytes);
    }

    public static byte[] CaptureZip(
        string slug,
        string? runId = "run-1",
        string overview = "How to file.",
        byte[]? png = null) =>
        Zip(
            ("nested/steps.json", Encoding.UTF8.GetBytes(CaptureBuilder.Json(slug, runId, overview))),
            ("01-list.png", png ?? [1, 2, 3]));
}

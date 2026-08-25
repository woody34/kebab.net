using Kebab.Infrastructure.Bus;

namespace Kebab.Infrastructure.Gcs;

/// <summary>GCS object-store plugin. Loaded by id <c>gcs</c>, never named by the host.</summary>
public sealed class GcsObjectPlugin : IObjectPlugin
{
    public string Id => "gcs";

    public IObjectStore Create(PluginContext context)
    {
        var bucket = context.Get("KEBAB_GCS_BUCKET") ?? "kebab";
        var project = context.Get("KEBAB_GCS_PROJECT") ?? "kebab";
        return new GcsObjectStore(project, bucket, context.Get("KEBAB_GCS_ENDPOINT"));
    }
}

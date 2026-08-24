using System.Runtime.InteropServices;

namespace Kebab.Infrastructure.Bus;

/// <summary>
/// Microsoft.Data.SqlClient (and similar dual-packaged libraries) put a
/// platform stub next to the plugin and the real implementation under
/// <c>runtimes/{unix|win}/lib</c>. <see cref="AssemblyDependencyResolver"/>
/// often returns the stub on macOS, so we probe RID folders ourselves.
/// </summary>
internal static class PluginRidProbe
{
    public static string? Find(string directory, string? simpleName)
    {
        if (string.IsNullOrEmpty(simpleName))
        {
            return null;
        }

        var fileName = simpleName + ".dll";
        foreach (var rid in Fallbacks())
        {
            var lib = Path.Combine(directory, "runtimes", rid, "lib");
            if (!Directory.Exists(lib))
            {
                continue;
            }

            var match = Directory.EnumerateFiles(lib, fileName, SearchOption.AllDirectories).FirstOrDefault();
            if (match is not null)
            {
                return match;
            }
        }

        return null;
    }

    public static IEnumerable<string> Fallbacks()
    {
        var rid = RuntimeInformation.RuntimeIdentifier;
        yield return rid;

        var dash = rid.IndexOf('-', StringComparison.Ordinal);
        if (dash > 0)
        {
            yield return rid[..dash];
        }

        if (OperatingSystem.IsWindows())
        {
            yield return "win";
            yield break;
        }

        yield return "unix";
    }
}

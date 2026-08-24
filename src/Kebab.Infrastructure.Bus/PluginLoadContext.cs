using System.Reflection;
using System.Runtime.Loader;

namespace Kebab.Infrastructure.Bus;

/// <summary>
/// Loads one plugin and its NuGet graph with <see cref="AssemblyDependencyResolver"/>
/// so RID-specific assemblies (Microsoft.Data.SqlClient on macOS/Linux) are used
/// instead of the platform stub that sits next to the plugin DLL.
/// </summary>
internal sealed class PluginLoadContext : AssemblyLoadContext
{
    private readonly AssemblyDependencyResolver _resolver;

    public PluginLoadContext(string pluginPath)
        : base(name: Path.GetFileNameWithoutExtension(pluginPath), isCollectible: false)
    {
        _resolver = new AssemblyDependencyResolver(pluginPath);
    }

    public string? ResolveAssemblyPath(AssemblyName assemblyName) =>
        _resolver.ResolveAssemblyToPath(assemblyName);

    protected override Assembly? Load(AssemblyName assemblyName)
    {
        if (IsHostContract(assemblyName.Name))
        {
            return null;
        }

        var path = _resolver.ResolveAssemblyToPath(assemblyName);
        return path is null ? null : LoadFromAssemblyPath(path);
    }

    protected override IntPtr LoadUnmanagedDll(string unmanagedDllName)
    {
        var path = _resolver.ResolveUnmanagedDllToPath(unmanagedDllName);
        return path is null ? IntPtr.Zero : LoadUnmanagedDllFromPath(path);
    }

    private static bool IsHostContract(string? name) =>
        name is "Kebab.Domain"
            or "Kebab.Contract"
            or "Kebab.Application"
            or "Kebab.Infrastructure.Bus"
            or "Kebab.Infrastructure.Assets"
            or "Kebab.Infrastructure.Auth";
}

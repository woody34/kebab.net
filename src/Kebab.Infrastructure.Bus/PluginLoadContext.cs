using System.Reflection;
using System.Runtime.Loader;

namespace Kebab.Infrastructure.Bus;

/// <summary>
/// Loads one plugin and its NuGet graph. Prefers RID-specific assemblies under
/// <c>runtimes/</c> because the SqlClient stub next to the plugin throws
/// <see cref="PlatformNotSupportedException"/> on macOS and Linux.
/// </summary>
internal sealed class PluginLoadContext : AssemblyLoadContext
{
    private readonly AssemblyDependencyResolver _resolver;
    private readonly string _directory;

    public PluginLoadContext(string pluginPath)
        : base(name: Path.GetFileNameWithoutExtension(pluginPath), isCollectible: false)
    {
        _directory = Path.GetDirectoryName(Path.GetFullPath(pluginPath))!;
        _resolver = new AssemblyDependencyResolver(pluginPath);
    }

    public string? ResolveAssemblyPath(AssemblyName assemblyName) =>
        PluginRidProbe.Find(_directory, assemblyName.Name)
        ?? _resolver.ResolveAssemblyToPath(assemblyName);

    protected override Assembly? Load(AssemblyName assemblyName)
    {
        if (IsHostContract(assemblyName.Name))
        {
            return null;
        }

        var path = ResolveAssemblyPath(assemblyName);
        return path is null ? null : LoadFromAssemblyPath(path);
    }

    protected override IntPtr LoadUnmanagedDll(string unmanagedDllName)
    {
        var path = _resolver.ResolveUnmanagedDllToPath(unmanagedDllName);
        return path is null ? IntPtr.Zero : LoadUnmanagedDllFromPath(path);
    }

    internal static bool IsHostContract(string? name) =>
        name is "Kebab.Domain"
            or "Kebab.Contract"
            or "Kebab.Application"
            or "Kebab.Infrastructure.Bus"
            or "Kebab.Infrastructure.Assets"
            or "Kebab.Infrastructure.Auth"
            // DataPluginBinding.Startup is IHostedService from the host's
            // Microsoft.Extensions.Hosting.Abstractions. Loading the 8.x copy
            // next to a plugin makes set_Startup a MissingMethodException.
            or "Microsoft.Extensions.Hosting.Abstractions"
            or "Microsoft.Extensions.Hosting";
}

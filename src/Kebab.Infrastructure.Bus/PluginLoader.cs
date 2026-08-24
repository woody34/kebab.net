using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.InteropServices;

namespace Kebab.Infrastructure.Bus;

/// <summary>
/// Loads <see cref="IDataPlugin"/> / <see cref="IObjectPlugin"/> from a path,
/// assembly name, or plugin id. The host has no vendor catalog: a new backend
/// is a DLL whose public type implements the contract.
/// </summary>
public static class PluginLoader
{
    private static readonly ConcurrentDictionary<string, byte> ProbeDirectories = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, PluginLoadContext> LoadContexts = new(StringComparer.OrdinalIgnoreCase);

    static PluginLoader()
    {
        AppDomain.CurrentDomain.AssemblyResolve += (_, args) =>
        {
            var simple = new AssemblyName(args.Name).Name;
            if (simple is null)
            {
                return null;
            }

            foreach (var directory in ProbeDirectories.Keys)
            {
                foreach (var candidate in AssemblyCandidates(directory, simple))
                {
                    if (File.Exists(candidate))
                    {
                        return Assembly.LoadFrom(candidate);
                    }
                }
            }

            return null;
        };
    }

    public static IDataPlugin LoadData(string spec, string? pluginDirectory = null) =>
        Load<IDataPlugin>(spec, pluginDirectory);

    public static IObjectPlugin LoadObject(string spec, string? pluginDirectory = null) =>
        Load<IObjectPlugin>(spec, pluginDirectory);

    public static IAuthPlugin LoadAuth(string spec, string? pluginDirectory = null) =>
        Load<IAuthPlugin>(spec, pluginDirectory);

    private static T Load<T>(string spec, string? pluginDirectory)
        where T : class
    {
        if (IsPathSpec(spec))
        {
            var full = Path.GetFullPath(spec);
            if (!File.Exists(full))
            {
                throw new InvalidOperationException($"Plugin assembly '{spec}' was not found.");
            }

            if (TryFirst<T>(LoadAssembly(full), out var fromPath) && fromPath is not null)
            {
                return fromPath;
            }

            throw new InvalidOperationException(
                $"Assembly '{spec}' does not export {typeof(T).Name}.");
        }

        if (TryMatch<T>(spec, AppDomain.CurrentDomain.GetAssemblies(), out var already) &&
            already is not null)
        {
            return already;
        }

        var loadErrors = new List<string>();
        foreach (var path in CandidatePaths(spec, pluginDirectory))
        {
            Assembly assembly;
            try
            {
                assembly = LoadAssembly(path);
            }
            catch (Exception ex)
            {
                RecordLoadError(loadErrors, path, ex);
                continue;
            }

            if (TryMatch<T>(spec, [assembly], out var plugin, loadErrors) && plugin is not null)
            {
                return plugin;
            }
        }

        throw new InvalidOperationException(NotFoundMessage<T>(spec, loadErrors));
    }

    private static bool TryMatch<T>(
        string spec,
        IEnumerable<Assembly> assemblies,
        out T? plugin,
        ICollection<string>? loadErrors = null)
        where T : class =>
        TryCreate(spec, assemblies, matchAny: false, out plugin, loadErrors);

    private static bool TryFirst<T>(Assembly assembly, out T? plugin)
        where T : class =>
        TryCreate(spec: "", [assembly], matchAny: true, out plugin);

    private static bool TryCreate<T>(
        string spec,
        IEnumerable<Assembly> assemblies,
        bool matchAny,
        out T? plugin,
        ICollection<string>? loadErrors = null)
        where T : class
    {
        foreach (var assembly in assemblies)
        {
            if (assembly.IsDynamic)
            {
                continue;
            }

            Type[] types;
            try
            {
                types = assembly.GetExportedTypes();
            }
            catch (Exception ex)
            {
                RecordLoadError(loadErrors, assembly.Location, ex);
                continue;
            }

            foreach (var type in types)
            {
                if (!typeof(T).IsAssignableFrom(type) || type.IsAbstract || type.GetConstructor(Type.EmptyTypes) is null)
                {
                    continue;
                }

                T candidate;
                try
                {
                    candidate = (T)Activator.CreateInstance(type)!;
                }
                catch (Exception ex)
                {
                    RecordLoadError(loadErrors, assembly.Location, ex);
                    continue;
                }

                if (matchAny || Matches(spec, candidate, assembly, type))
                {
                    plugin = candidate;
                    return true;
                }
            }
        }

        plugin = null;
        return false;
    }

    private static string NotFoundMessage<T>(string spec, IReadOnlyList<string> loadErrors)
    {
        var message =
            $"No {typeof(T).Name} matched '{spec}'. Publish an assembly that implements {typeof(T).Name} "
            + "and set KEBAB_DATA_PLUGIN / KEBAB_OBJECT_PLUGIN / KEBAB_AUTH_PLUGIN to its id, assembly name, or path. "
            + "Optional KEBAB_PLUGIN_DIR is scanned for plugin DLLs.";
        if (loadErrors.Count == 0)
        {
            return message;
        }

        const int limit = 8;
        var shown = string.Join("; ", loadErrors.Take(limit));
        var more = loadErrors.Count > limit ? $" ({loadErrors.Count - limit} more)" : "";
        return message + " Load errors: " + shown + more;
    }

    private static void RecordLoadError(ICollection<string>? loadErrors, string path, Exception ex)
    {
        if (loadErrors is null)
        {
            return;
        }

        var where = string.IsNullOrWhiteSpace(path) ? "(unknown assembly)" : path;
        var detail = $"{where}: {ex.GetType().Name}: {ex.Message}";
        if (ex is ReflectionTypeLoadException reflected)
        {
            foreach (var inner in reflected.LoaderExceptions.OfType<Exception>().Take(5))
            {
                detail += " — " + inner.Message;
            }
        }
        else if (ex.InnerException is not null)
        {
            detail += " — " + ex.InnerException.Message;
        }

        loadErrors.Add(detail);
    }

    private static bool Matches<T>(string spec, T candidate, Assembly assembly, Type type)
        where T : class
    {
        var id = candidate switch
        {
            IDataPlugin data => data.Id,
            IObjectPlugin objects => objects.Id,
            IAuthPlugin auth => auth.Id,
            _ => null,
        };

        if (string.Equals(id, spec, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (string.Equals(type.Name, spec, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(type.FullName, spec, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var assemblyName = assembly.GetName().Name;
        return string.Equals(assemblyName, spec, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsPathSpec(string spec) =>
        spec.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
        || spec.Contains(Path.DirectorySeparatorChar)
        || spec.Contains(Path.AltDirectorySeparatorChar);

    private static IEnumerable<string> CandidatePaths(string spec, string? pluginDirectory)
    {
        var pluginRoot = Path.GetFullPath(
            string.IsNullOrWhiteSpace(pluginDirectory)
                ? Path.Combine(AppContext.BaseDirectory, "plugins")
                : pluginDirectory);

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var file in EnumeratePluginAssemblies(AppContext.BaseDirectory, recursive: false))
        {
            if (seen.Add(file))
            {
                yield return file;
            }
        }

        if (Directory.Exists(pluginRoot))
        {
            foreach (var file in EnumeratePluginAssemblies(pluginRoot, recursive: true))
            {
                if (seen.Add(file))
                {
                    yield return file;
                }
            }
        }

        var named = spec.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? spec : spec + ".dll";
        foreach (var root in new[] { AppContext.BaseDirectory, pluginRoot })
        {
            var path = Path.Combine(root, named);
            if (File.Exists(path) && seen.Add(path))
            {
                yield return path;
            }
        }
    }

    private static IEnumerable<string> EnumeratePluginAssemblies(string root, bool recursive)
    {
        if (!Directory.Exists(root))
        {
            yield break;
        }

        var option = recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;
        foreach (var file in Directory.EnumerateFiles(root, "*.dll", option))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}node_modules{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                || file.Contains($"{Path.AltDirectorySeparatorChar}node_modules{Path.AltDirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                || file.Contains($"{Path.DirectorySeparatorChar}runtimes{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                || file.Contains($"{Path.AltDirectorySeparatorChar}runtimes{Path.AltDirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            var fileName = Path.GetFileName(file);
            if (fileName.StartsWith("Kebab.Plugin.", StringComparison.OrdinalIgnoreCase)
                || fileName.StartsWith("Kebab.Infrastructure.", StringComparison.OrdinalIgnoreCase)
                || (recursive && LooksLikeThirdPartyPlugin(file, root)))
            {
                yield return file;
            }
        }
    }

    /// <summary>
    /// A DLL sitting in the plugin directory (not a host or package assembly)
    /// is eligible even if it does not use the Kebab.Plugin.* name.
    /// </summary>
    private static bool LooksLikeThirdPartyPlugin(string file, string pluginRoot)
    {
        var fileName = Path.GetFileName(file);
        if (fileName.StartsWith("Microsoft.", StringComparison.OrdinalIgnoreCase)
            || fileName.StartsWith("System.", StringComparison.OrdinalIgnoreCase)
            || fileName.StartsWith("Azure.", StringComparison.OrdinalIgnoreCase)
            || fileName.StartsWith("MongoDB.", StringComparison.OrdinalIgnoreCase)
            || fileName.StartsWith("Kebab.", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var relative = Path.GetRelativePath(pluginRoot, file);
        return relative.Count(character => character is '/' or '\\') <= 1;
    }

    private static Assembly LoadAssembly(string path)
    {
        var full = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(full);
        if (directory is not null)
        {
            ProbeDirectories.TryAdd(directory, 0);
        }

        var deps = Path.ChangeExtension(full, ".deps.json");
        if (File.Exists(deps) && IsPluginDirectory(directory))
        {
            var context = LoadContexts.GetOrAdd(full, static pluginPath => new PluginLoadContext(pluginPath));
            var alreadyInContext = context.Assemblies.FirstOrDefault(assembly =>
                string.Equals(assembly.Location, full, StringComparison.OrdinalIgnoreCase));
            return alreadyInContext ?? context.LoadFromAssemblyPath(full);
        }

        var name = Path.GetFileNameWithoutExtension(full);
        var loaded = AppDomain.CurrentDomain.GetAssemblies()
            .FirstOrDefault(assembly =>
                !assembly.IsDynamic
                && string.Equals(assembly.GetName().Name, name, StringComparison.OrdinalIgnoreCase));
        if (loaded is not null)
        {
            return loaded;
        }

        return Assembly.LoadFrom(full);
    }

    private static IEnumerable<string> AssemblyCandidates(string directory, string simple)
    {
        var fileName = simple + ".dll";
        foreach (var rid in RidFallbacks())
        {
            var lib = Path.Combine(directory, "runtimes", rid, "lib");
            if (!Directory.Exists(lib))
            {
                continue;
            }

            foreach (var match in Directory.EnumerateFiles(lib, fileName, SearchOption.AllDirectories))
            {
                yield return match;
            }
        }

        yield return Path.Combine(directory, fileName);
    }

    private static IEnumerable<string> RidFallbacks()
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

    private static bool IsPluginDirectory(string? directory)
    {
        if (directory is null)
        {
            return false;
        }

        var parts = directory.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return parts.Any(part => part.Equals("plugins", StringComparison.OrdinalIgnoreCase));
    }
}

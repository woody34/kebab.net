using System.Reflection;

namespace Kebab.Infrastructure.Bus;

/// <summary>
/// Loads <see cref="IDataPlugin"/> / <see cref="IObjectPlugin"/> from a path,
/// assembly name, or plugin id. The host has no vendor catalog: a new backend
/// is a DLL whose public type implements the contract.
/// </summary>
public static class PluginLoader
{
    public static IDataPlugin LoadData(string spec, string? pluginDirectory = null) =>
        Load<IDataPlugin>(spec, pluginDirectory);

    public static IObjectPlugin LoadObject(string spec, string? pluginDirectory = null) =>
        Load<IObjectPlugin>(spec, pluginDirectory);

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

        foreach (var path in CandidatePaths(spec, pluginDirectory))
        {
            Assembly assembly;
            try
            {
                assembly = LoadAssembly(path);
            }
            catch (Exception)
            {
                continue;
            }

            if (TryMatch<T>(spec, [assembly], out var plugin) && plugin is not null)
            {
                return plugin;
            }
        }

        throw new InvalidOperationException(
            $"No {typeof(T).Name} matched '{spec}'. Publish an assembly that implements {typeof(T).Name} "
            + "and set KEBAB_DATA_PLUGIN / KEBAB_OBJECT_PLUGIN to its id, assembly name, or path. "
            + "Optional KEBAB_PLUGIN_DIR is scanned for plugin DLLs.");
    }

    private static bool TryMatch<T>(string spec, IEnumerable<Assembly> assemblies, out T? plugin)
        where T : class =>
        TryCreate(spec, assemblies, matchAny: false, out plugin);

    private static bool TryFirst<T>(Assembly assembly, out T? plugin)
        where T : class =>
        TryCreate(spec: "", [assembly], matchAny: true, out plugin);

    private static bool TryCreate<T>(
        string spec,
        IEnumerable<Assembly> assemblies,
        bool matchAny,
        out T? plugin)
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
            catch (Exception)
            {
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
                catch (Exception)
                {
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

    private static bool Matches<T>(string spec, T candidate, Assembly assembly, Type type)
        where T : class
    {
        var id = candidate switch
        {
            IDataPlugin data => data.Id,
            IObjectPlugin objects => objects.Id,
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

        var bases = new List<string> { AppContext.BaseDirectory, pluginRoot };

        foreach (var root in bases.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!Directory.Exists(root))
            {
                continue;
            }

            var named = Path.Combine(
                root,
                spec.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? spec : spec + ".dll");
            if (File.Exists(named))
            {
                yield return named;
            }

            var scanAll = string.Equals(
                Path.GetFullPath(root),
                pluginRoot,
                StringComparison.OrdinalIgnoreCase);
            foreach (var file in Directory.EnumerateFiles(root, "*.dll"))
            {
                var fileName = Path.GetFileName(file);
                if (scanAll
                    || fileName.StartsWith("Kebab.Infrastructure.", StringComparison.OrdinalIgnoreCase)
                    || fileName.StartsWith("Kebab.Plugin.", StringComparison.OrdinalIgnoreCase))
                {
                    yield return file;
                }
            }
        }
    }

    private static Assembly LoadAssembly(string path)
    {
        var full = Path.GetFullPath(path);
        var name = Path.GetFileNameWithoutExtension(full);
        var loaded = AppDomain.CurrentDomain.GetAssemblies()
            .FirstOrDefault(assembly =>
                !assembly.IsDynamic
                && string.Equals(assembly.GetName().Name, name, StringComparison.OrdinalIgnoreCase));
        return loaded ?? Assembly.LoadFrom(full);
    }
}

using System.Net.Http.Json;
using System.Reflection;
using Kebab.Infrastructure.Bus;
using Kebab.Infrastructure.Sql;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Kebab.Api.Tests;

public sealed class PluginHostTests
{
    [Fact]
    public void Loads_the_memory_data_plugin_by_id()
    {
        var plugin = PluginLoader.LoadData("memory");
        Assert.Equal("memory", plugin.Id);
        var binding = plugin.Create(new PluginContext(_ => null));
        Assert.NotNull(binding.Stores.Articles);
        Assert.Null(binding.Startup);
    }

    [Fact]
    public void Loads_memory_and_filesystem_object_plugins_by_id()
    {
        Assert.Equal("memory", PluginLoader.LoadObject("memory").Id);
        var filesystem = PluginLoader.LoadObject("filesystem");
        Assert.Equal("filesystem", filesystem.Id);
        var directory = Path.Combine(Path.GetTempPath(), "kebab-plugin-fs-" + Guid.NewGuid().ToString("n"));
        Directory.CreateDirectory(directory);
        try
        {
            var store = filesystem.Create(new PluginContext(key => key == "KEBAB_ASSET_DIR" ? directory : null));
            Assert.NotNull(store);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Loads_sql_mongo_azure_and_gcs_plugins_by_id()
    {
        Assert.Equal("sqlserver", PluginLoader.LoadData("sqlserver").Id);
        Assert.Equal("mongodb", PluginLoader.LoadData("mongodb").Id);
        Assert.Equal("azure", PluginLoader.LoadObject("azure").Id);
        Assert.Equal("gcs", PluginLoader.LoadObject("gcs").Id);
    }

    [Fact]
    public void Loads_a_data_plugin_from_an_assembly_path()
    {
        var path = typeof(SqlStores).Assembly.Location;
        var plugin = PluginLoader.LoadData(path);
        Assert.Equal("sqlserver", plugin.Id);
    }

    [Fact]
    public void Loads_memory_jwt_better_auth_and_entra_plugins_by_id()
    {
        Assert.Equal("memory", PluginLoader.LoadAuth("memory").Id);
        Assert.Equal("jwt", PluginLoader.LoadAuth("jwt").Id);
        Assert.Equal("better-auth", PluginLoader.LoadAuth("better-auth").Id);
        Assert.Equal("entra", PluginLoader.LoadAuth("entra").Id);
    }

    [Fact]
    public async Task Reports_entra_when_that_auth_plugin_is_selected()
    {
        using var factory = new EntraAuthPluginFactory();
        var body = await factory.CreateClient().GetFromJsonAsync<PluginIdBody>("/api/auth/plugin");
        Assert.Equal("entra", body!.Id);
    }

    [Fact]
    public void Unknown_data_plugin_is_rejected()
    {
        var error = Assert.Throws<InvalidOperationException>(() => PluginLoader.LoadData("not-a-plugin"));
        Assert.Contains("IDataPlugin", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Reports_why_a_plugin_dll_in_the_plugin_directory_failed_to_load()
    {
        var directory = Path.Combine(Path.GetTempPath(), "kebab-plugin-bad-" + Guid.NewGuid().ToString("n"));
        Directory.CreateDirectory(directory);
        try
        {
            File.WriteAllBytes(Path.Combine(directory, "Kebab.Plugin.Broken.dll"), [0x4D, 0x5A, 0x90, 0x00]);
            var error = Assert.Throws<InvalidOperationException>(
                () => PluginLoader.LoadData("not-a-plugin", directory));
            Assert.Contains("Load errors", error.Message, StringComparison.Ordinal);
            Assert.Contains("Kebab.Plugin.Broken.dll", error.Message, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData("sqlserver", "Kebab.Plugin.Sql.dll", "Microsoft.EntityFrameworkCore.SqlServer.dll")]
    [InlineData("azure", "Kebab.Plugin.AzureBlobs.dll", "Azure.Storage.Blobs.dll")]
    [InlineData("gcs", "Kebab.Plugin.Gcs.dll", "Google.Cloud.Storage.V1.dll")]
    [InlineData("entra-auth", "Kebab.Plugin.EntraAuth.dll", "System.IdentityModel.Tokens.Jwt.dll")]
    public void Copies_plugin_nuget_assemblies_next_to_the_plugin_so_compose_can_load_them(
        string pluginFolder,
        string pluginDll,
        string dependencyDll)
    {
        var output = PluginProjectOutput(pluginFolder, pluginDll);
        Assert.True(
            File.Exists(Path.Combine(output, dependencyDll)),
            $"{pluginDll} must copy {dependencyDll} next to itself so the host plugins folder can resolve it.");

        var hostPlugins = Path.Combine(Path.GetDirectoryName(typeof(Program).Assembly.Location)!, "plugins");
        if (!File.Exists(Path.Combine(hostPlugins, pluginDll)))
        {
            hostPlugins = Path.Combine(KebabRoot(), "src", "Kebab.Api", "bin");
            var staged = Directory.GetFiles(hostPlugins, pluginDll, SearchOption.AllDirectories);
            Assert.NotEmpty(staged);
            hostPlugins = Path.GetDirectoryName(staged[0])!;
        }

        Assert.True(
            File.Exists(Path.Combine(hostPlugins, dependencyDll)),
            $"The host plugins folder must include {dependencyDll} so KEBAB_*_PLUGIN can load {pluginFolder}.");
    }

    [Fact]
    public void Mongodb_plugin_binds_index_startup_to_the_host_hosted_service()
    {
        var dll = Path.Combine(PluginProjectOutput("mongodb", "Kebab.Plugin.Mongo.dll"), "Kebab.Plugin.Mongo.dll");
        var context = new PluginLoadContext(dll);
        var hosting = context.LoadFromAssemblyName(new AssemblyName("Microsoft.Extensions.Hosting.Abstractions"));
        Assert.Same(typeof(IHostedService).Assembly, hosting);

        var plugin = PluginLoader.LoadData(dll);
        var binding = plugin.Create(new PluginContext(key =>
            key == "KEBAB_MONGO_URL" ? "mongodb://127.0.0.1:27017" : null));
        Assert.NotNull(binding.Startup);
        Assert.IsAssignableFrom<IHostedService>(binding.Startup);

        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["KEBAB_DATA_PLUGIN"] = dll,
                ["KEBAB_MONGO_URL"] = "mongodb://127.0.0.1:27017",
                ["KEBAB_OBJECT_PLUGIN"] = "memory",
                ["KEBAB_BUS"] = "loopback",
            })
            .Build();
        Program.RegisterStores(services, configuration);
        using var provider = services.BuildServiceProvider();
        var hosted = provider.GetServices<IHostedService>().ToList();
        Assert.Contains(hosted, service => service is DataPlugin);
        Assert.Equal(2, hosted.Count);
    }

    [Fact]
    public void Better_auth_express_catch_all_names_the_wildcard()
    {
        var source = File.ReadAllText(Path.Combine(KebabRoot(), "plugins", "better-auth", "server", "src", "server.mjs"));
        Assert.DoesNotContain("\"/api/auth/*\"", source, StringComparison.Ordinal);
        Assert.Contains("/api/auth/*splat", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Better_auth_server_migrates_sqlite_before_seeding()
    {
        var server = File.ReadAllText(Path.Combine(KebabRoot(), "plugins", "better-auth", "server", "src", "server.mjs"));
        var migrate = server.IndexOf("runMigrations", StringComparison.Ordinal);
        var seed = server.LastIndexOf("seedUsers(", StringComparison.Ordinal);
        Assert.True(migrate >= 0, "Better Auth must create the user table before seed SELECT/sign-up.");
        Assert.True(seed > migrate, "seedUsers must run after runMigrations.");

        var index = File.ReadAllText(Path.Combine(KebabRoot(), "plugins", "better-auth", "server", "src", "index.mjs"));
        Assert.Contains("migrateAndSeed", index, StringComparison.Ordinal);
    }

    [Fact]
    public void Sqlserver_host_plugin_resolves_the_rid_specific_sqlclient_not_the_platform_stub()
    {
        var dll = HostPluginAssembly("Kebab.Plugin.Sql.dll");
        Assert.True(
            File.Exists(Path.ChangeExtension(dll, ".deps.json")),
            "AssemblyDependencyResolver needs Kebab.Plugin.Sql.deps.json next to the plugin.");

        var unix = Path.Combine(Path.GetDirectoryName(dll)!, "runtimes", "unix", "lib");
        var win = Path.Combine(Path.GetDirectoryName(dll)!, "runtimes", "win", "lib");
        Assert.True(
            Directory.Exists(unix) || Directory.Exists(win),
            "RID-specific Microsoft.Data.SqlClient must be staged under runtimes/unix or runtimes/win.");

        var resolver = new PluginLoadContext(dll);
        var sqlClient = resolver.ResolveAssemblyPath(new AssemblyName("Microsoft.Data.SqlClient"));
        Assert.NotNull(sqlClient);
        Assert.Contains(
            $"{Path.DirectorySeparatorChar}runtimes{Path.DirectorySeparatorChar}",
            sqlClient,
            StringComparison.OrdinalIgnoreCase);

        var sqlClientAssembly = resolver.LoadFromAssemblyName(new AssemblyName("Microsoft.Data.SqlClient"));
        var connectionType = sqlClientAssembly.GetType("Microsoft.Data.SqlClient.SqlConnection", throwOnError: true)!;
        var connection = Activator.CreateInstance(connectionType, "Server=127.0.0.1");
        Assert.NotNull(connection);

        var error = Record.Exception(() =>
        {
            var plugin = PluginLoader.LoadData(dll);
            plugin.Create(new PluginContext(key =>
                key == "KEBAB_SQLSERVER_CONNECTION"
                    ? "Server=127.0.0.1,1433;User Id=sa;Password=x;TrustServerCertificate=True;Connect Timeout=1"
                    : null));
        });
        Assert.False(
            error is PlatformNotSupportedException,
            "SqlClient must use the unix/win assembly, not the platform stub. " + error);
    }

    [Fact]
    public void Api_assembly_does_not_compile_against_vendor_persistence_plugins()
    {
        var names = typeof(Program).Assembly.GetReferencedAssemblies().Select(assembly => assembly.Name).ToHashSet();
        Assert.DoesNotContain("Kebab.Plugin.Memory", names);
        Assert.DoesNotContain("Kebab.Plugin.Mongo", names);
        Assert.DoesNotContain("Kebab.Plugin.Sql", names);
        Assert.DoesNotContain("Kebab.Plugin.AzureBlobs", names);
        Assert.DoesNotContain("Kebab.Plugin.Gcs", names);
        Assert.DoesNotContain("Kebab.Plugin.FileSystem", names);
        Assert.DoesNotContain("Kebab.Infrastructure.Sql", names);
        Assert.DoesNotContain("Kebab.Infrastructure.Mongo", names);
        Assert.DoesNotContain("Kebab.Infrastructure.AzureBlobs", names);
        Assert.DoesNotContain("Kebab.Infrastructure.Gcs", names);
        Assert.DoesNotContain("Kebab.Plugin.MemoryAuth", names);
        Assert.DoesNotContain("Kebab.Plugin.JwtAuth", names);
        Assert.DoesNotContain("Kebab.Plugin.BetterAuth", names);
        Assert.DoesNotContain("Kebab.Plugin.EntraAuth", names);
        Assert.DoesNotContain("Kebab.Infrastructure.MemoryAuth", names);
        Assert.DoesNotContain("Kebab.Infrastructure.JwtAuth", names);
        Assert.DoesNotContain("Kebab.Infrastructure.BetterAuth", names);
        Assert.DoesNotContain("Kebab.Infrastructure.EntraAuth", names);
    }

    [Fact]
    public void Host_refuses_to_start_when_the_data_plugin_is_unknown()
    {
        using var factory = new UnknownDataPluginFactory();
        var error = Assert.ThrowsAny<Exception>(() => factory.CreateClient());
        Assert.Contains("not-a-plugin", error.ToString(), StringComparison.Ordinal);
    }

    private sealed record PluginIdBody(string Id);

    private static string HostPluginAssembly(string assemblyFileName)
    {
        var candidates = new List<string>();
        var hostPlugins = Path.Combine(Path.GetDirectoryName(typeof(Program).Assembly.Location)!, "plugins");
        if (Directory.Exists(hostPlugins))
        {
            candidates.AddRange(Directory.GetFiles(hostPlugins, assemblyFileName, SearchOption.AllDirectories));
        }

        var apiBin = Path.Combine(KebabRoot(), "src", "Kebab.Api", "bin");
        if (Directory.Exists(apiBin))
        {
            candidates.AddRange(Directory.GetFiles(apiBin, assemblyFileName, SearchOption.AllDirectories));
        }

        var staged = candidates.FirstOrDefault(path =>
        {
            var directory = Path.GetDirectoryName(path)!;
            return File.Exists(Path.ChangeExtension(path, ".deps.json"))
                && (Directory.Exists(Path.Combine(directory, "runtimes", "unix"))
                    || Directory.Exists(Path.Combine(directory, "runtimes", "win")));
        });
        Assert.True(
            staged is not null,
            $"Expected {assemblyFileName} staged with deps.json and runtimes/ under the host plugins folder.");
        return staged;
    }

    private static string PluginProjectOutput(string pluginFolder, string assemblyFileName)
    {
        var bin = Path.Combine(KebabRoot(), "plugins", pluginFolder, "bin");
        Assert.True(Directory.Exists(bin), $"Expected plugin build output at {bin}");
        var matches = Directory.GetFiles(bin, assemblyFileName, SearchOption.AllDirectories);
        Assert.NotEmpty(matches);
        return Path.GetDirectoryName(matches[0])!;
    }

    private static string KebabRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "plugins", "sqlserver")))
            {
                return dir.FullName;
            }
        }

        throw new DirectoryNotFoundException("Could not locate apps/kebab from the test output directory.");
    }
}

public sealed class UnknownDataPluginFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        var settings = KebabWebFactory.HermeticSettings();
        settings["KEBAB_DATA_PLUGIN"] = "not-a-plugin";
        settings["KEBAB_REPOSITORY"] = "";
        KebabWebFactory.Harden(builder, settings);
    }
}

public sealed class EntraAuthPluginFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        var settings = KebabWebFactory.HermeticSettings();
        settings["KEBAB_AUTH"] = "";
        settings["KEBAB_AUTH_PLUGIN"] = "entra";
        settings["KEBAB_ENTRA_AUTHORITY"] = "http://127.0.0.1:8443/tenant/v2.0";
        settings["KEBAB_ENTRA_CLIENT_ID"] = "test-client";
        settings["KEBAB_ENTRA_ALLOW_HTTP"] = "true";
        KebabWebFactory.Harden(builder, settings);
    }
}

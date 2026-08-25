using System.Net.Http.Json;
using Kebab.Domain;
using Kebab.Infrastructure.Bus;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Kebab.Api.Tests;

public sealed class PluginHostTests
{
    [Fact]
    public void Loopback_binds_in_memory_consumers_and_bus_clients()
    {
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["KEBAB_BUS"] = "loopback",
                ["KEBAB_DEV_TOKENS"] = MemoryAuthMap(),
            })
            .Build();
        Program.RegisterStores(services, configuration, isDevelopment: true);
        using var provider = services.BuildServiceProvider();

        Assert.IsType<LoopbackMessageBus>(provider.GetRequiredService<IMessageBus>());
        Assert.IsType<BusArticleRepository>(provider.GetRequiredService<IArticleRepository>());
        Assert.IsType<BusObjectStore>(provider.GetRequiredService<IObjectStore>());
        Assert.IsType<BusAssetStore>(provider.GetRequiredService<IAssetStore>());
        Assert.IsType<SidecarAuthPlugin>(provider.GetRequiredService<IAuthVerifier>());
        Assert.Equal("sidecar", provider.GetRequiredService<IAuthPlugin>().Id);

        var hosted = provider.GetServices<IHostedService>().ToList();
        Assert.Contains(hosted, service => service is DataPlugin);
        Assert.Contains(hosted, service => service is ObjectStorePlugin);
        Assert.Contains(hosted, service => service is AuthStorePlugin);
    }

    [Fact]
    public void Nats_does_not_bind_in_process_consumers()
    {
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["KEBAB_BUS"] = "nats",
                ["KEBAB_NATS_URL"] = "nats://127.0.0.1:1",
            })
            .Build();
        Program.RegisterStores(services, configuration, isDevelopment: true);
        using var provider = services.BuildServiceProvider();

        var hosted = provider.GetServices<IHostedService>().ToList();
        Assert.Contains(hosted, service => service is NatsMessageBus);
        Assert.DoesNotContain(hosted, service => service is DataPlugin);
        Assert.DoesNotContain(hosted, service => service is ObjectStorePlugin);
        Assert.DoesNotContain(hosted, service => service is AuthStorePlugin);
        Assert.IsType<SidecarAuthPlugin>(provider.GetRequiredService<IAuthVerifier>());
        Assert.IsType<BusObjectStore>(provider.GetRequiredService<IObjectStore>());
    }

    [Fact]
    public void A_stale_in_process_data_plugin_id_fails_closed()
    {
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["KEBAB_BUS"] = "nats",
                ["KEBAB_DATA_PLUGIN"] = "mongodb",
            })
            .Build();
        var error = Assert.Throws<InvalidOperationException>(
            () => Program.RegisterStores(services, configuration, isDevelopment: true));
        Assert.Contains("In-process data plugins were removed", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Jwt_auth_plugin_id_fails_closed()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["KEBAB_AUTH"] = "jwt" })
            .Build();
        var error = Assert.Throws<InvalidOperationException>(
            () => Program.ValidateAuth(configuration, isDevelopment: true));
        Assert.Contains("In-process auth plugins were removed", error.Message, StringComparison.Ordinal);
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
        Assert.Contains("kebab.auth.>", index, StringComparison.Ordinal);
    }

    [Fact]
    public void Api_assembly_does_not_compile_against_vendor_persistence_plugins()
    {
        var names = typeof(Program).Assembly.GetReferencedAssemblies().Select(assembly => assembly.Name).ToHashSet();
        Assert.DoesNotContain("Kebab.Plugin.Mongo", names);
        Assert.DoesNotContain("Kebab.Plugin.Sql", names);
        Assert.DoesNotContain("Kebab.Plugin.AzureBlobs", names);
        Assert.DoesNotContain("Kebab.Plugin.Gcs", names);
        Assert.DoesNotContain("Kebab.Plugin.FileSystem", names);
        Assert.DoesNotContain("Kebab.Plugin.JwtAuth", names);
        Assert.DoesNotContain("Kebab.Plugin.BetterAuth", names);
        Assert.DoesNotContain("Kebab.Plugin.EntraAuth", names);
    }

    [Fact]
    public void Vendor_in_process_plugin_projects_and_the_dll_loader_are_gone()
    {
        var root = KebabRoot();
        string[] gone =
        [
            "mongodb/Kebab.Plugin.Mongo.csproj",
            "sqlserver/Kebab.Plugin.Sql.csproj",
            "azure/Kebab.Plugin.AzureBlobs.csproj",
            "gcs/Kebab.Plugin.Gcs.csproj",
            "filesystem/Kebab.Plugin.FileSystem.csproj",
            "jwt-auth/Kebab.Plugin.JwtAuth.csproj",
            "better-auth/Kebab.Plugin.BetterAuth.csproj",
            "entra-auth/Kebab.Plugin.EntraAuth.csproj",
        ];
        foreach (var relative in gone)
        {
            Assert.False(File.Exists(Path.Combine(root, "plugins", relative)), relative);
        }

        Assert.False(File.Exists(Path.Combine(root, "src", "Kebab.Infrastructure.Bus", "PluginLoader.cs")));
        Assert.False(File.Exists(Path.Combine(root, "src", "Kebab.Infrastructure.Bus", "PluginLoadContext.cs")));
    }

    private static string MemoryAuthMap() =>
        """{"dev-reader":{"uid":"u1","name":"Rhea","email":"rhea@kebab.local","password":"reader","roles":["Reader"]}}""";

    private static string KebabRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "plugins", "mongodb-ts")))
            {
                return dir.FullName;
            }
        }

        throw new DirectoryNotFoundException("Could not locate apps/kebab from the test output directory.");
    }
}

using System.Text.Json;
using Kebab.Domain;
using Kebab.Infrastructure.Bus;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Kebab.Api.Tests;

public sealed class BusHostTests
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
        Assert.IsType<BusAuthClient>(provider.GetRequiredService<IAuthVerifier>());

        var hosted = provider.GetServices<IHostedService>().ToList();
        Assert.Contains(hosted, service => service is DataConsumer);
        Assert.Contains(hosted, service => service is ObjectStoreConsumer);
        Assert.Contains(hosted, service => service is AuthStoreConsumer);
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
        Assert.Contains(hosted, service => service is SidecarReadiness);
        Assert.DoesNotContain(hosted, service => service is DataConsumer);
        Assert.DoesNotContain(hosted, service => service is ObjectStoreConsumer);
        Assert.DoesNotContain(hosted, service => service is AuthStoreConsumer);
        Assert.IsType<BusAuthClient>(provider.GetRequiredService<IAuthVerifier>());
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
        Assert.Contains("In-process plugins were removed", error.Message, StringComparison.Ordinal);
        Assert.Contains("KEBAB_DATA_PLUGIN=mongodb", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_leftover_memory_plugin_id_fails_closed_on_loopback()
    {
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["KEBAB_BUS"] = "loopback",
                ["KEBAB_REPOSITORY"] = "memory",
            })
            .Build();
        var error = Assert.Throws<InvalidOperationException>(
            () => Program.RegisterStores(services, configuration, isDevelopment: true));
        Assert.Contains("KEBAB_REPOSITORY=memory", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Jwt_auth_plugin_id_fails_closed()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["KEBAB_AUTH"] = "jwt" })
            .Build();
        var error = Assert.Throws<InvalidOperationException>(
            () => Program.ValidateAuth(configuration, isDevelopment: true));
        Assert.Contains("In-process plugins were removed", error.Message, StringComparison.Ordinal);
        Assert.Contains("KEBAB_AUTH=jwt", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Better_auth_express_catch_all_names_the_wildcard()
    {
        var source = File.ReadAllText(Path.Combine(KebabRoot(), "apps", "sidecar-better-auth", "src", "server.mjs"));
        Assert.DoesNotContain("\"/api/auth/*\"", source, StringComparison.Ordinal);
        Assert.Contains("/api/auth/*splat", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Better_auth_server_migrates_sqlite_before_seeding()
    {
        var server = File.ReadAllText(Path.Combine(KebabRoot(), "apps", "sidecar-better-auth", "src", "server.mjs"));
        var migrate = server.IndexOf("runMigrations", StringComparison.Ordinal);
        var seed = server.LastIndexOf("seedUsers(", StringComparison.Ordinal);
        Assert.True(migrate >= 0, "Better Auth must create the user table before seed SELECT/sign-up.");
        Assert.True(seed > migrate, "seedUsers must run after runMigrations.");
        Assert.Contains("returned: true", server, StringComparison.Ordinal);

        var bus = File.ReadAllText(Path.Combine(KebabRoot(), "apps", "sidecar-better-auth", "src", "bus.mjs"));
        Assert.Contains("userWithRole", bus, StringComparison.Ordinal);

        var index = File.ReadAllText(Path.Combine(KebabRoot(), "apps", "sidecar-better-auth", "src", "index.mjs"));
        Assert.Contains("migrateAndSeed", index, StringComparison.Ordinal);
        Assert.Contains("kebab.auth.>", index, StringComparison.Ordinal);
    }

    [Fact]
    public void Api_assembly_does_not_compile_against_plugin_projects()
    {
        var names = typeof(Program).Assembly.GetReferencedAssemblies().Select(assembly => assembly.Name).ToHashSet();
        Assert.DoesNotContain("Kebab.Plugin.Memory", names);
        Assert.DoesNotContain("Kebab.Plugin.MemoryAuth", names);
        Assert.DoesNotContain("Kebab.Plugin.Mongo", names);
        Assert.DoesNotContain("Kebab.Plugin.Sql", names);
        Assert.DoesNotContain("Kebab.Plugin.AzureBlobs", names);
        Assert.DoesNotContain("Kebab.Plugin.Gcs", names);
        Assert.DoesNotContain("Kebab.Plugin.FileSystem", names);
        Assert.DoesNotContain("Kebab.Plugin.JwtAuth", names);
        Assert.DoesNotContain("Kebab.Plugin.BetterAuth", names);
        Assert.DoesNotContain("Kebab.Plugin.EntraAuth", names);
        Assert.DoesNotContain("Kebab.Sidecar.Sql", names);
        Assert.DoesNotContain("Kebab.Sidecar.AzureBlobs", names);
        Assert.DoesNotContain("Kebab.Sidecar.FileSystem", names);
        Assert.DoesNotContain("Kebab.Sidecar.JwtAuth", names);
        Assert.DoesNotContain("Kebab.Sidecar.EntraAuth", names);
        Assert.DoesNotContain("Kebab.Sidecar.Memory", names);
    }

    [Fact]
    public void Entra_demo_shortcuts_are_read_from_host_env()
    {
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["KEBAB_BUS"] = "loopback",
                ["KEBAB_ENTRA_DEMO"] =
                    """[{"email":"rhea@kebab.local","password":"reader","name":"Rhea","roles":["Reader"]}]""",
            })
            .Build();
        Program.RegisterStores(services, configuration, isDevelopment: true);
        using var provider = services.BuildServiceProvider();

        var accounts = provider.GetRequiredService<BusAuthClient>().DemoLogins();
        Assert.Equal("rhea@kebab.local", Assert.Single(accounts).Email);
    }

    [Fact]
    public void In_process_plugin_projects_and_the_dll_loader_are_gone()
    {
        var root = KebabRoot();
        string[] gone =
        [
            "plugins/memory/Kebab.Plugin.Memory.csproj",
            "plugins/memory-auth/Kebab.Plugin.MemoryAuth.csproj",
            "plugins/mongodb/Kebab.Plugin.Mongo.csproj",
            "plugins/sqlserver/Kebab.Plugin.Sql.csproj",
            "plugins/azure/Kebab.Plugin.AzureBlobs.csproj",
            "plugins/gcs/Kebab.Plugin.Gcs.csproj",
            "plugins/filesystem/Kebab.Plugin.FileSystem.csproj",
            "plugins/jwt-auth/Kebab.Plugin.JwtAuth.csproj",
            "plugins/better-auth/Kebab.Plugin.BetterAuth.csproj",
            "plugins/entra-auth/Kebab.Plugin.EntraAuth.csproj",
        ];
        foreach (var relative in gone)
        {
            Assert.False(File.Exists(Path.Combine(root, relative)), relative);
        }

        Assert.False(File.Exists(Path.Combine(root, "libs", "Kebab.Infrastructure.Bus", "PluginLoader.cs")));
        Assert.False(File.Exists(Path.Combine(root, "libs", "Kebab.Infrastructure.Bus", "PluginLoadContext.cs")));
        Assert.False(File.Exists(Path.Combine(root, "libs", "Kebab.Infrastructure.Bus", "PluginContracts.cs")));
        Assert.True(File.Exists(Path.Combine(root, "libs", "Kebab.Infrastructure.Memory", "Kebab.Infrastructure.Memory.csproj")));
        Assert.True(File.Exists(Path.Combine(root, "libs", "Kebab.Infrastructure.MemoryAuth", "Kebab.Infrastructure.MemoryAuth.csproj")));
        string[] sidecars =
        [
            "apps/sidecar-memory/Kebab.Sidecar.Memory.csproj",
            "apps/sidecar-sqlserver/Kebab.Sidecar.Sql.csproj",
            "apps/sidecar-azure/Kebab.Sidecar.AzureBlobs.csproj",
            "apps/sidecar-filesystem/Kebab.Sidecar.FileSystem.csproj",
            "apps/sidecar-jwt-auth/Kebab.Sidecar.JwtAuth.csproj",
            "apps/sidecar-entra-auth/Kebab.Sidecar.EntraAuth.csproj",
        ];
        foreach (var relative in sidecars)
        {
            Assert.True(File.Exists(Path.Combine(root, relative)), relative);
        }
    }

    [Fact]
    public void Nats_request_reply_uses_the_shared_inbox()
    {
        Assert.Equal(
            NATS.Client.Core.NatsRequestReplyMode.SharedInbox,
            NatsMessageBus.Options("nats://127.0.0.1:4222", retryOnInitialConnect: false).RequestReplyMode);
    }

    [Fact]
    public void Sidecar_host_connects_before_binding_consumers()
    {
        var source = File.ReadAllText(Path.Combine(KebabRoot(), "libs", "Kebab.Infrastructure.Bus", "NatsSidecar.cs"));
        var start = source.IndexOf("await host.StartAsync", StringComparison.Ordinal);
        var bind = source.IndexOf("bind(nats)", StringComparison.Ordinal);
        Assert.True(start >= 0, "NatsSidecar must start the NATS connection first.");
        Assert.True(bind > start, "Consumers must bind after NATS is connected.");
        Assert.Contains("kebab sidecar subscribed", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Health_stays_unavailable_until_nats_sidecars_reply()
    {
        var health = File.ReadAllText(Path.Combine(KebabRoot(), "apps", "api", "Transport", "MachineEndpoints.cs"));
        Assert.Contains("waiting_for_sidecars", health, StringComparison.Ordinal);
        Assert.Contains("SidecarReadiness", health, StringComparison.Ordinal);
    }

    [Fact]
    public void Dev_ui_waits_for_the_api_health_endpoint_before_ng_serve()
    {
        var moon = File.ReadAllText(Path.Combine(KebabRoot(), "moon.yml"));
        Assert.Contains("tools/dev-ui.mjs", moon, StringComparison.Ordinal);
        var script = File.ReadAllText(Path.Combine(KebabRoot(), "tools", "dev-ui.mjs"));
        Assert.Contains("/api/health", script, StringComparison.Ordinal);
        Assert.Contains("npm", script, StringComparison.Ordinal);
        Assert.Contains("--prefix", script, StringComparison.Ordinal);
        Assert.Contains("web", script, StringComparison.Ordinal);
        Assert.Contains("start", script, StringComparison.Ordinal);
    }

    [Fact]
    public void Start_deps_tasks_cover_each_compose_stack()
    {
        var moon = File.ReadAllText(Path.Combine(KebabRoot(), "moon.yml"));
        Assert.Contains("deps-start:", moon, StringComparison.Ordinal);
        Assert.Contains("deps-start-ms:", moon, StringComparison.Ordinal);
        Assert.Contains("deps-start-os:", moon, StringComparison.Ordinal);
        Assert.Contains("deps-stop:", moon, StringComparison.Ordinal);
        Assert.Contains("tools/deps.mjs start", moon, StringComparison.Ordinal);
        Assert.Contains("tools/deps.mjs start-ms", moon, StringComparison.Ordinal);
        Assert.Contains("tools/deps.mjs start-os", moon, StringComparison.Ordinal);
        Assert.Contains("tools/deps.mjs stop", moon, StringComparison.Ordinal);

        var script = File.ReadAllText(Path.Combine(KebabRoot(), "tools", "deps.mjs"));
        Assert.Contains("docker-compose.yml", script, StringComparison.Ordinal);
        Assert.Contains("docker-compose-ms.yml", script, StringComparison.Ordinal);
        Assert.Contains("docker-compose.os.yml", script, StringComparison.Ordinal);
        Assert.Contains(".env.compose", script, StringComparison.Ordinal);
        Assert.Contains(".env.compose.ms", script, StringComparison.Ordinal);
        Assert.Contains(".env.compose.os", script, StringComparison.Ordinal);
    }

    [Fact]
    public void Docs_capture_is_a_windows_safe_node_script_that_loads_dotenv()
    {
        var moon = File.ReadAllText(Path.Combine(KebabRoot(), "moon.yml"));
        Assert.Contains("tools/docs-capture.mjs", moon, StringComparison.Ordinal);

        var script = File.ReadAllText(Path.Combine(KebabRoot(), "tools", "docs-capture.mjs"));
        Assert.Contains("hydrateProcessEnv", script, StringComparison.Ordinal);
        Assert.Contains("CAPTURE_DOCS", script, StringComparison.Ordinal);
        Assert.Contains("KEBAB_DOCS_PUBLISH", script, StringComparison.Ordinal);
        Assert.Contains("playwright", script, StringComparison.Ordinal);
        Assert.Contains("polish", script, StringComparison.Ordinal);
        Assert.DoesNotContain("/tmp/", script, StringComparison.Ordinal);
        Assert.DoesNotContain("set -euo pipefail", script, StringComparison.Ordinal);

        var capture = File.ReadAllText(Path.Combine(KebabRoot(), "apps", "e2e", "package.json"));
        Assert.DoesNotContain("CAPTURE_DOCS=1", capture, StringComparison.Ordinal);
    }

    [Fact]
    public void Compose_stacks_start_data_object_and_auth_sidecars()
    {
        var root = KebabRoot();
        var memory = File.ReadAllText(Path.Combine(root, "docker-compose.yml"));
        var sql = File.ReadAllText(Path.Combine(root, "docker-compose-ms.yml"));
        var mongo = File.ReadAllText(Path.Combine(root, "docker-compose.os.yml"));
        foreach (var compose in new[] { memory, sql, mongo })
        {
            Assert.Contains("data-sidecar:", compose, StringComparison.Ordinal);
            Assert.Contains("object-sidecar:", compose, StringComparison.Ordinal);
            Assert.Contains("auth-sidecar:", compose, StringComparison.Ordinal);
            Assert.Contains("compose.nats.yml", compose, StringComparison.Ordinal);
        }

        Assert.Contains("apps/sidecar-memory/Dockerfile", memory, StringComparison.Ordinal);
        Assert.Contains("command: [\"data\"]", memory, StringComparison.Ordinal);
        Assert.Contains("command: [\"objects\"]", memory, StringComparison.Ordinal);
        Assert.Contains("command: [\"auth\"]", memory, StringComparison.Ordinal);
        Assert.Contains("name: kebab", memory, StringComparison.Ordinal);
        Assert.DoesNotContain("sqlserver:", memory, StringComparison.Ordinal);
        Assert.DoesNotContain("mongodb:", memory, StringComparison.Ordinal);

        Assert.Contains("apps/sidecar-sqlserver/Dockerfile", sql, StringComparison.Ordinal);
        Assert.Contains("apps/sidecar-azure/Dockerfile", sql, StringComparison.Ordinal);
        Assert.Contains("apps/sidecar-entra-auth/Dockerfile", sql, StringComparison.Ordinal);
        Assert.Contains("entra-seed:", sql, StringComparison.Ordinal);
        Assert.Contains("service_completed_successfully", sql, StringComparison.Ordinal);
        Assert.Contains("name: kebab-ms", sql, StringComparison.Ordinal);

        Assert.Contains("apps/sidecar-mongodb", mongo, StringComparison.Ordinal);
        Assert.Contains("apps/sidecar-gcs", mongo, StringComparison.Ordinal);
        Assert.Contains("apps/sidecar-better-auth", mongo, StringComparison.Ordinal);
        Assert.Contains("KEBAB_GCS_ENDPOINT: http://gcs:4443", mongo, StringComparison.Ordinal);
        Assert.Contains("http://gcs:4443", mongo, StringComparison.Ordinal);
        Assert.DoesNotContain("http://127.0.0.1:4443", mongo, StringComparison.Ordinal);
        Assert.Contains("name: kebab-os", mongo, StringComparison.Ordinal);

        var natsCompose = File.ReadAllText(Path.Combine(root, "compose.nats.yml"));
        Assert.DoesNotContain("--max_payload", natsCompose, StringComparison.Ordinal);
        Assert.Contains("nats.conf", natsCompose, StringComparison.Ordinal);
        Assert.Contains("network_mode: service:nats", natsCompose, StringComparison.Ordinal);
        Assert.Contains("kebab.events.>", natsCompose, StringComparison.Ordinal);
        Assert.DoesNotContain("sub -t 'kebab.>'", natsCompose, StringComparison.Ordinal);
        var natsConf = File.ReadAllText(Path.Combine(root, "nats.conf"));
        Assert.Contains("max_payload: 64MB", natsConf, StringComparison.Ordinal);
    }

    [Fact]
    public void Typescript_sidecars_keep_tsx_installed_when_the_image_omits_dev_dependencies()
    {
        foreach (var plugin in new[] { "sidecar-mongodb", "sidecar-gcs" })
        {
            var dir = Path.Combine(KebabRoot(), "apps", plugin);
            var dockerfile = File.ReadAllText(Path.Combine(dir, "Dockerfile"));
            Assert.Contains("npm ci --omit=dev", dockerfile, StringComparison.Ordinal);
            Assert.Contains("\"node\", \"--import\", \"tsx\"", dockerfile, StringComparison.Ordinal);

            using var package = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "package.json")));
            Assert.True(
                package.RootElement.GetProperty("dependencies").TryGetProperty("tsx", out _),
                $"{plugin} must keep tsx in dependencies so the Alpine image can start.");
            if (package.RootElement.TryGetProperty("devDependencies", out var devDependencies))
            {
                Assert.False(
                    devDependencies.TryGetProperty("tsx", out _),
                    $"{plugin} must not also list tsx as a devDependency; npm ci --omit=dev would drop it.");
            }

            using var lockfile = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "package-lock.json")));
            var tsx = lockfile.RootElement.GetProperty("packages").GetProperty("node_modules/tsx");
            Assert.False(
                tsx.TryGetProperty("dev", out var dev) && dev.GetBoolean(),
                $"{plugin} package-lock marks tsx as dev; the compose sidecar would start without a runtime.");
        }
    }

    [Fact]
    public void Compose_env_files_carry_the_machine_tokens_seed_needs()
    {
        var root = KebabRoot();
        foreach (var file in new[] { ".env.compose", ".env.compose.ms", ".env.compose.os" })
        {
            var env = File.ReadAllText(Path.Combine(root, file));
            Assert.Contains("KEBAB_INGEST_TOKEN=dev-ingest-token", env, StringComparison.Ordinal);
            Assert.Contains("KEBAB_PUBLISH_TOKEN=dev-publish-token", env, StringComparison.Ordinal);
            Assert.Contains("KEBAB_REVIEWER_TOKEN=dev-reviewer", env, StringComparison.Ordinal);
        }
    }

    private static string MemoryAuthMap() =>
        """{"dev-reader":{"uid":"u1","name":"Rhea","email":"rhea@kebab.local","password":"reader","roles":["Reader"]}}""";

    private static string KebabRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "apps", "sidecar-mongodb")))
            {
                return dir.FullName;
            }
        }

        throw new DirectoryNotFoundException("Could not locate the kebab.net repository root from the test output directory.");
    }
}

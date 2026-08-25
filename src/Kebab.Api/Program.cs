using System.Text.Json;
using Kebab.Api;
using Kebab.Application;
using Kebab.Contract;
using Kebab.Domain;
using Kebab.Infrastructure.Auth;
using Kebab.Infrastructure.Bus;
using Microsoft.AspNetCore.StaticFiles;

var builder = WebApplication.CreateBuilder(args);
Program.LoadDotEnv(builder.Configuration);

builder.Services.AddControllers();
builder.Services.AddSingleton(Program.ResolveTenant(builder.Configuration));
builder.Services.AddSingleton(Program.ResolveRegistries(builder.Configuration));
var auth = Program.ResolveAuth(builder.Configuration, builder.Environment.IsDevelopment());
builder.Services.AddSingleton(auth.Plugin);
builder.Services.AddSingleton(auth.Verifier);
builder.Services.AddSingleton(Program.ResolveSessionTickets(builder.Configuration, builder.Environment.IsDevelopment()));
builder.Services.AddSingleton(Program.ResolveMergePolicy(builder.Configuration));
Program.RegisterStores(builder.Services, builder.Configuration);
builder.Services.AddSingleton<IngestService>();
builder.Services.AddSingleton<VerificationService>();
builder.Services.AddSingleton<WorkflowService>();
builder.Services.AddSingleton<ReaderService>();
builder.Services.AddSingleton<ReviewService>();
builder.Services.AddSingleton<RecordService>();

var app = builder.Build();
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapControllers();

// /assets stays unauthenticated by design: readers load media through <img>
// and <video> elements, which cannot attach the bearer session header. Keys
// are unguessable (slug/revision-guid/filename) and the stores refuse any key
// that resolves outside the asset root.
var assetContentTypes = new FileExtensionContentTypeProvider();
app.MapGet("/assets/{**key}", async (string key, IAssetStore store) =>
{
    var bytes = await store.Get(key);
    if (!bytes.IsOk || bytes.Value is null)
    {
        return Results.NotFound();
    }

    var contentType = assetContentTypes.TryGetContentType(key, out var type)
        ? type
        : "application/octet-stream";
    // Range requests are required for HTML video seeking; a full-body write
    // makes chapter buttons appear to do nothing.
    return Results.File(bytes.Value, contentType, enableRangeProcessing: true);
});

// Unknown /api routes are errors, not SPA entry points — the frontend treats
// an index.html answer on /api as a bug.
app.MapFallback("/api/{**rest}", () => Results.NotFound(new ErrorBody("Not found")));
app.MapFallbackToFile("index.html");
app.Run();

public partial class Program
{
    /// <summary>
    /// Loads the nearest-ancestor .env into configuration. The walk stops at
    /// the first .env found and never crosses a repository boundary (a
    /// directory containing .git). The process environment is not mutated,
    /// and .env is the weakest source: a key that already has a real
    /// environment variable — or any other configured value, such as a test
    /// host setting — is never taken from the file.
    /// </summary>
    public static void LoadDotEnv(ConfigurationManager configuration)
    {
        var directory = Directory.GetCurrentDirectory();
        while (directory is not null)
        {
            var path = Path.Combine(directory, ".env");
            if (File.Exists(path))
            {
                configuration.AddInMemoryCollection(ParseDotEnv(configuration, File.ReadAllLines(path)));
                return;
            }

            if (Directory.Exists(Path.Combine(directory, ".git")) || File.Exists(Path.Combine(directory, ".git")))
            {
                return;
            }

            directory = Directory.GetParent(directory)?.FullName;
        }
    }

    private static Dictionary<string, string?> ParseDotEnv(IConfiguration configured, IEnumerable<string> lines)
    {
        var values = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var line in lines)
        {
            var trimmed = line.Trim();
            if (trimmed.Length == 0 || trimmed.StartsWith('#'))
            {
                continue;
            }

            var split = trimmed.Split('=', 2);
            if (split.Length != 2)
            {
                // Deliberate parity with the reference implementation: a
                // malformed line fails startup instead of being skipped.
                throw new InvalidOperationException($"Malformed .env line: {trimmed}");
            }

            var key = split[0].Trim();
            var value = split[1].Trim().Trim('\'').Trim('"');
            if (Environment.GetEnvironmentVariable(key) is null && configured[key] is null)
            {
                values[key] = value;
            }
        }

        return values;
    }

    public static TenantConfig ResolveTenant(IConfiguration configuration)
    {
        var tenant = TenantConfig.Default();
        var light = tenant.Theme.Light;
        var dark = tenant.Theme.Dark;

        // The combined KEBAB_TENANT_THEME applies first so the per-scheme
        // KEBAB_TENANT_THEME_LIGHT/_DARK overrides stay the more specific
        // word and win.
        if (Configured(configuration, "KEBAB_TENANT_THEME") is { } combined)
        {
            using var document = JsonDocument.Parse(combined);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new InvalidOperationException("KEBAB_TENANT_THEME must be a JSON object.");
            }

            if (document.RootElement.TryGetProperty("light", out var lightOverlay))
            {
                light = ThemeTokens.Merge(light, lightOverlay);
            }

            if (document.RootElement.TryGetProperty("dark", out var darkOverlay))
            {
                dark = ThemeTokens.Merge(dark, darkOverlay);
            }
        }

        light = ThemeTokens.Merge(light, Configured(configuration, "KEBAB_TENANT_THEME_LIGHT"));
        dark = ThemeTokens.Merge(dark, Configured(configuration, "KEBAB_TENANT_THEME_DARK"));

        return tenant with
        {
            AppTitle = Configured(configuration, "KEBAB_TENANT_APP_TITLE") ?? tenant.AppTitle,
            LogoText = Configured(configuration, "KEBAB_TENANT_LOGO_TEXT") ?? tenant.LogoText,
            DocIdPrefix = Configured(configuration, "KEBAB_TENANT_DOC_ID_PREFIX") ?? tenant.DocIdPrefix,
            SupportContact = Configured(configuration, "KEBAB_TENANT_SUPPORT_CONTACT") ?? tenant.SupportContact,
            Theme = new TenantTheme(light, dark),
        };
    }

    public static Registries ResolveRegistries(IConfiguration configuration) =>
        Registries.Load(
            Configured(configuration, "KEBAB_NOTIFICATION_CATALOG"),
            Configured(configuration, "KEBAB_STANDARDS_REGISTRY"));

    public static LoadedAuth ResolveAuth(IConfiguration configuration, bool isDevelopment)
    {
        var spec = Configured(configuration, "KEBAB_AUTH_PLUGIN")
            ?? Configured(configuration, "KEBAB_AUTH")
            ?? "memory";
        if (spec.Equals("static", StringComparison.OrdinalIgnoreCase))
        {
            spec = "memory";
        }

        var memoryLike = spec.Equals("memory", StringComparison.OrdinalIgnoreCase);
        if (memoryLike && Configured(configuration, "KEBAB_DEV_TOKENS") is null && !isDevelopment)
        {
            throw new InvalidOperationException(
                "Memory auth is selected but KEBAB_DEV_TOKENS is not set. "
                + "The built-in dev tokens are only available in the Development environment; "
                + "configure KEBAB_DEV_TOKENS or switch KEBAB_AUTH_PLUGIN to jwt, better-auth, or entra.");
        }

        if (spec.Equals("jwt", StringComparison.OrdinalIgnoreCase)
            && Configured(configuration, "KEBAB_JWT_SECRET") is null)
        {
            throw new InvalidOperationException("JWT auth is selected but KEBAB_JWT_SECRET is not set.");
        }

        var pluginDirectory = Configured(configuration, "KEBAB_PLUGIN_DIR");
        var plugin = PluginLoader.LoadAuth(spec, pluginDirectory);
        var binding = plugin.Create(new PluginContext(key => Configured(configuration, key)));
        return new LoadedAuth(plugin, binding.Verifier);
    }

    public static SessionTickets ResolveSessionTickets(IConfiguration configuration, bool isDevelopment)
    {
        var secret = Configured(configuration, "KEBAB_SESSION_SECRET")
            ?? Configured(configuration, "KEBAB_JWT_SECRET");
        if (secret is null)
        {
            if (!isDevelopment)
            {
                throw new InvalidOperationException(
                    "KEBAB_SESSION_SECRET is required outside Development so login cookies can be signed.");
            }

            secret = "kebab-dev-session-secret-change-me!!";
        }

        if (secret.Length < 32)
        {
            throw new InvalidOperationException("KEBAB_SESSION_SECRET must be at least 32 characters.");
        }

        return new SessionTickets(secret);
    }

    public static MergePolicy ResolveMergePolicy(IConfiguration configuration)
    {
        var min = uint.TryParse(Configured(configuration, "KEBAB_MERGE_MIN_APPROVALS"), out var parsed) ? parsed : 1u;
        if (min == 0)
        {
            min = 1;
        }

        var block = !bool.TryParse(Configured(configuration, "KEBAB_MERGE_BLOCK_ON_CHANGES"), out var parsedBlock) || parsedBlock;
        return new MergePolicy(min, block);
    }

    public static void RegisterStores(IServiceCollection services, IConfiguration configuration)
    {
        var bus = Configured(configuration, "KEBAB_BUS") ?? "loopback";
        switch (bus.ToLowerInvariant())
        {
            case "loopback":
                services.AddSingleton<IMessageBus, LoopbackMessageBus>();
                break;
            case "nats":
                {
                    var url = Configured(configuration, "KEBAB_NATS_URL") ?? "nats://127.0.0.1:4222";
                    var nats = new NatsMessageBus(url);
                    services.AddSingleton(nats);
                    services.AddSingleton<IMessageBus>(nats);
                    services.AddHostedService(_ => nats);
                    break;
                }

            default:
                throw new InvalidOperationException(
                    $"KEBAB_BUS={bus} is not supported. Use loopback or nats.");
        }

        var pluginDirectory = Configured(configuration, "KEBAB_PLUGIN_DIR");
        var context = new PluginContext(key => Configured(configuration, key));

        var dataSpec = Configured(configuration, "KEBAB_DATA_PLUGIN")
            ?? Configured(configuration, "KEBAB_REPOSITORY")
            ?? "memory";
        var dataPlugin = PluginLoader.LoadData(dataSpec, pluginDirectory);
        var binding = dataPlugin.Create(context);
        services.AddSingleton(binding.Stores);
        if (binding.Startup is { } startup)
        {
            // AddHostedService infers T from the factory's return type. Passing
            // the IHostedService variable is rejected because T would be
            // IHostedService itself, indistinguishable from other hosted services.
            services.AddHostedService(_ => new DataPluginStartup(startup));
        }

        services.AddSingleton<DataPlugin>();
        services.AddHostedService(provider => provider.GetRequiredService<DataPlugin>());
        services.AddSingleton<IArticleRepository, BusArticleRepository>();
        services.AddSingleton<IReviewRepository, BusReviewRepository>();
        services.AddSingleton<IVerificationRepository, BusVerificationRepository>();
        services.AddSingleton<IBookmarkRepository, BusBookmarkRepository>();
        services.AddSingleton<ISubscriptionRepository, BusSubscriptionRepository>();
        services.AddSingleton<IFeedbackRepository, BusFeedbackRepository>();
        services.AddSingleton<IArticleRequestRepository, BusArticleRequestRepository>();
        services.AddSingleton<INotificationRepository, BusNotificationRepository>();
        services.AddSingleton<IProfileRepository, BusProfileRepository>();
        services.AddSingleton<IHelpfulnessRepository, BusHelpfulnessRepository>();
        services.AddSingleton<IPrintAuditRepository, BusPrintAuditRepository>();
        services.AddSingleton<IAppearanceRepository, BusAppearanceRepository>();
        services.AddSingleton<IEventPublisher, BusEventPublisher>();

        var assetDir = Configured(configuration, "KEBAB_ASSET_DIR");
        var assetBase = Configured(configuration, "KEBAB_ASSET_BASE_URL") ?? "/assets";
        var objectSpec = Configured(configuration, "KEBAB_OBJECT_PLUGIN")
            ?? Configured(configuration, "KEBAB_ASSET_STORE")
            ?? (assetDir is null ? "memory" : "filesystem");
        var objectPlugin = PluginLoader.LoadObject(objectSpec, pluginDirectory);
        services.AddSingleton(objectPlugin.Create(context));

        services.AddSingleton<IAssetStore>(provider =>
            new BusAssetStore(provider.GetRequiredService<IObjectStore>(), assetBase));
    }

    private sealed class DataPluginStartup(IHostedService inner) : IHostedService
    {
        public Task StartAsync(CancellationToken cancellationToken) => inner.StartAsync(cancellationToken);

        public Task StopAsync(CancellationToken cancellationToken) => inner.StopAsync(cancellationToken);
    }

    /// <summary>Reads a key treating an empty value as absent, so a test or an
    /// operator can blank a key to fall back to the built-in default.</summary>
    private static string? Configured(IConfiguration configuration, string key)
    {
        var value = configuration[key];
        return string.IsNullOrEmpty(value) ? null : value;
    }
}

public sealed record LoadedAuth(IAuthPlugin Plugin, IAuthVerifier Verifier);

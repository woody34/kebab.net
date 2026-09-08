using System.Text.Json;
using Kebab.Api;
using Kebab.Application;
using Kebab.Contract;
using Kebab.Domain;
using Kebab.Infrastructure.Auth;
using Kebab.Infrastructure.Bus;
using Kebab.Infrastructure.Images;
using Kebab.Infrastructure.Memory;
using Kebab.Infrastructure.MemoryAuth;
using Microsoft.Extensions.Logging.Abstractions;

var builder = WebApplication.CreateBuilder(args);
Program.LoadDotEnv(builder.Configuration);

builder.Services.AddControllers().AddKebabApiContract();
builder.Services.AddSingleton(Program.ResolveTenant(builder.Configuration));
builder.Services.AddSingleton(Program.ResolveRegistries(builder.Configuration));
builder.Services.AddSingleton(Program.ResolveSessionTickets(builder.Configuration, builder.Environment.IsDevelopment()));
builder.Services.AddSingleton(ForwardedIngress.Resolve(builder.Configuration, builder.Environment.IsDevelopment()));
builder.Services.AddSingleton(Program.ResolveLoginThrottlePolicy(builder.Configuration));
builder.Services.AddSingleton<CookieSessions>();
builder.Services.AddSingleton(Program.ResolveMergePolicy(builder.Configuration));
Program.RegisterStores(builder.Services, builder.Configuration, builder.Environment.IsDevelopment());
builder.Services.AddSingleton<IngestService>();
builder.Services.AddSingleton<VerificationService>();
builder.Services.AddSingleton<WorkflowService>();
builder.Services.AddSingleton<ReaderService>();
builder.Services.AddSingleton<ReviewService>();
builder.Services.AddSingleton<RecordService>();

var app = builder.Build();
// Before anything reads the scheme or the caller's address. Only runs at all
// where an operator has named a proxy to trust; see ForwardedIngress.
var ingress = app.Services.GetRequiredService<ForwardedIngress>();
if (ingress.Forwarding is { } forwarding)
{
    app.UseForwardedHeaders(forwarding);
}

app.UseExceptionHandler(ExceptionHandling.Configure);
app.UseKebabSecurityHeaders();
// Hashed chunks can be cached forever, but index.html names them, so it
// must always be revalidated or a browser keeps loading a stale build.
// The hash is base64url, so it is mixed case and can contain - and _:
// main-EB4JZVSS.js, chunk-DjKPheuq.js and chunk-61-l5M_G.js are all builder
// output. An uppercase-only pattern matched three of eighteen assets and left
// the rest, 6.3 MB of route chunks included, with no cache header at all.
var HashedAsset = new System.Text.RegularExpressions.Regex(@"-[A-Za-z0-9_-]{8}\.(js|css)$");
// Anything else in the build output — favicon, icon — keeps its name across
// deploys, so it can only be cached for as long as we would tolerate a stale
// one. Nothing here is user-specific, which is why it may be public at all;
// every authenticated response is refused the cache entirely, below.
string? CachePolicy(string name) =>
    name == "index.html" ? "no-cache"
        : HashedAsset.IsMatch(name) ? "public, max-age=31536000, immutable"
        : "public, max-age=3600";

var staticTypes = StaticCompression.ContentTypes();
var spaFiles = new StaticFileOptions
{
    ContentTypeProvider = staticTypes,
    OnPrepareResponse = ctx => StaticCompression.Decorate(ctx, staticTypes, CachePolicy),
};
app.UseDefaultFiles();
app.UsePrecompressedFiles();
app.UseStaticFiles(spaFiles);
app.MapControllers();
app.MapAssets();

// Unknown /api routes are errors, not SPA entry points — the frontend treats
// an index.html answer on /api as a bug.
app.MapFallback("/api/{**rest}", () => Results.NotFound(new ErrorBody("Not found")));
app.MapFallbackToFile("index.html", spaFiles);
app.Run();

public partial class Program
{
    private static readonly JsonSerializerOptions DemoJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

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

    private static Dictionary<string, string?> ParseDotEnv(ConfigurationManager configured, IEnumerable<string> lines)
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

    /// <summary>
    /// How many failed sign-ins a subject gets, over what window, and how long
    /// it is refused after that. Configurable because the right numbers depend
    /// on who is signing in and from where; the defaults are loose enough that
    /// a person mistyping a password will not meet them.
    /// </summary>
    public static LoginThrottlePolicy ResolveLoginThrottlePolicy(IConfiguration configuration)
    {
        var fallback = LoginThrottlePolicy.Default;
        var max = int.TryParse(Configured(configuration, "KEBAB_LOGIN_MAX_FAILURES"), out var parsed) && parsed > 0
            ? parsed
            : fallback.MaxFailures;
        var window = int.TryParse(Configured(configuration, "KEBAB_LOGIN_WINDOW_SECONDS"), out var seconds) && seconds > 0
            ? TimeSpan.FromSeconds(seconds)
            : fallback.Window;
        var refusal = int.TryParse(Configured(configuration, "KEBAB_LOGIN_REFUSAL_SECONDS"), out var refused) && refused > 0
            ? TimeSpan.FromSeconds(refused)
            : fallback.Refusal;
        return new LoginThrottlePolicy(max, window, refusal);
    }

    public static void RegisterStores(
        IServiceCollection services,
        IConfiguration configuration,
        bool isDevelopment = true)
    {
        var bus = Configured(configuration, "KEBAB_BUS") ?? "loopback";
        var loopback = bus.Equals("loopback", StringComparison.OrdinalIgnoreCase);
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
                    services.AddSingleton(provider =>
                        new SidecarReadiness(
                            provider.GetRequiredService<IMessageBus>(),
                            provider.GetService<ILogger<SidecarReadiness>>()
                                ?? NullLogger<SidecarReadiness>.Instance));
                    services.AddHostedService(provider => provider.GetRequiredService<SidecarReadiness>());
                    break;
                }

            default:
                throw new InvalidOperationException(
                    $"KEBAB_BUS={bus} is not supported. Use loopback or nats.");
        }

        LeftoverPlugins.Refuse(
            Configured(configuration, "KEBAB_DATA_PLUGIN"), "KEBAB_DATA_PLUGIN");
        LeftoverPlugins.Refuse(
            Configured(configuration, "KEBAB_REPOSITORY"), "KEBAB_REPOSITORY");
        LeftoverPlugins.Refuse(
            Configured(configuration, "KEBAB_OBJECT_PLUGIN"), "KEBAB_OBJECT_PLUGIN");
        LeftoverPlugins.Refuse(
            Configured(configuration, "KEBAB_ASSET_STORE"), "KEBAB_ASSET_STORE");
        LeftoverPlugins.Refuse(
            Configured(configuration, "KEBAB_AUTH_PLUGIN"), "KEBAB_AUTH_PLUGIN");
        LeftoverPlugins.Refuse(
            Configured(configuration, "KEBAB_AUTH"), "KEBAB_AUTH");
        LeftoverPlugins.Refuse(
            Configured(configuration, "KEBAB_PLUGIN_DIR"), "KEBAB_PLUGIN_DIR");

        if (loopback
            && Configured(configuration, "KEBAB_DEV_TOKENS") is null
            && !isDevelopment)
        {
            throw new InvalidOperationException(
                "KEBAB_BUS=loopback requires KEBAB_DEV_TOKENS outside Development. "
                + "The built-in dev tokens are only available in the Development environment.");
        }

        if (loopback)
        {
            services.AddSingleton(_ => MemoryStores.Create());
            services.AddSingleton<DataConsumer>();
            services.AddHostedService(provider => provider.GetRequiredService<DataConsumer>());
            services.AddSingleton<MemoryObjectStore>();
            services.AddSingleton(provider =>
                new ObjectStoreConsumer(
                    provider.GetRequiredService<IMessageBus>(),
                    provider.GetRequiredService<MemoryObjectStore>()));
            services.AddHostedService(provider => provider.GetRequiredService<ObjectStoreConsumer>());
            services.AddSingleton(_ => new MemoryAuthVerifier(
                Configured(configuration, "KEBAB_DEV_TOKENS") ?? MemoryAuthAccounts.TokenMap));
            services.AddSingleton(provider =>
                new AuthStoreConsumer(
                    provider.GetRequiredService<IMessageBus>(),
                    provider.GetRequiredService<MemoryAuthVerifier>()));
            services.AddHostedService(provider => provider.GetRequiredService<AuthStoreConsumer>());
        }

        services.AddSingleton(provider =>
            new BusAuthClient(provider.GetRequiredService<IMessageBus>(), DemoLogins(configuration, isDevelopment)));
        services.AddSingleton<IAuthVerifier>(provider => provider.GetRequiredService<BusAuthClient>());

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
        services.AddSingleton<ILoginThrottle, BusLoginThrottle>();
        services.AddSingleton<ISessionRegistry, BusSessionRegistry>();
        services.AddSingleton<IEventPublisher, BusEventPublisher>();

        services.AddSingleton<IImageCodec, SkiaImageCodec>();
        services.AddSingleton<DerivativeCache>();

        var assetBase = Configured(configuration, "KEBAB_ASSET_BASE_URL") ?? "/assets";
        services.AddSingleton<IObjectStore, BusObjectStore>();
        services.AddSingleton<IAssetStore>(provider =>
            new BusAssetStore(provider.GetRequiredService<IObjectStore>(), assetBase));
    }

    public static void ValidateAuth(IConfiguration configuration, bool isDevelopment)
    {
        var bus = Configured(configuration, "KEBAB_BUS") ?? "loopback";
        var loopback = bus.Equals("loopback", StringComparison.OrdinalIgnoreCase);
        LeftoverPlugins.Refuse(
            Configured(configuration, "KEBAB_AUTH_PLUGIN"), "KEBAB_AUTH_PLUGIN");
        LeftoverPlugins.Refuse(
            Configured(configuration, "KEBAB_AUTH"), "KEBAB_AUTH");
        if (loopback
            && Configured(configuration, "KEBAB_DEV_TOKENS") is null
            && !isDevelopment)
        {
            throw new InvalidOperationException(
                "KEBAB_BUS=loopback requires KEBAB_DEV_TOKENS outside Development. "
                + "The built-in dev tokens are only available in the Development environment.");
        }

        if (loopback)
        {
            _ = new MemoryAuthVerifier(
                Configured(configuration, "KEBAB_DEV_TOKENS") ?? MemoryAuthAccounts.TokenMap);
        }
    }

    private static IReadOnlyList<DemoLogin> DemoLogins(IConfiguration configuration, bool isDevelopment)
    {
        var demo = Configured(configuration, "KEBAB_BETTER_AUTH_DEMO")
            ?? Configured(configuration, "KEBAB_ENTRA_DEMO");
        if (demo is not null)
        {
            return JsonSerializer.Deserialize<List<DemoLogin>>(demo, DemoJsonOptions)
                   ?? [];
        }

        var tokens = Configured(configuration, "KEBAB_DEV_TOKENS");
        if (tokens is not null)
        {
            return new MemoryAuthVerifier(tokens).DemoLogins();
        }

        return isDevelopment
            ? new MemoryAuthVerifier(MemoryAuthAccounts.TokenMap).DemoLogins()
            : [];
    }

    /// <summary>Reads a key treating an empty value as absent, so a test or an
    /// operator can blank a key to fall back to the built-in default.</summary>
    private static string? Configured(IConfiguration configuration, string key)
    {
        var value = configuration[key];
        return string.IsNullOrEmpty(value) ? null : value;
    }
}

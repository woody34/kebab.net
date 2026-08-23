using System.Text.Json;
using Kebab.Api;
using Kebab.Application;
using Kebab.Contract;
using Kebab.Domain;
using Kebab.Infrastructure.Assets;
using Kebab.Infrastructure.Auth;
using Kebab.Infrastructure.Bus;
using Kebab.Infrastructure.AzureBlobs;
using Kebab.Infrastructure.Memory;
using Kebab.Infrastructure.Mongo;
using Kebab.Infrastructure.Sql;
using Microsoft.AspNetCore.StaticFiles;
using MongoDB.Driver;

var builder = WebApplication.CreateBuilder(args);
Program.LoadDotEnv(builder.Configuration);

builder.Services.AddControllers();
builder.Services.AddSingleton(Program.ResolveTenant(builder.Configuration));
builder.Services.AddSingleton(Program.ResolveRegistries(builder.Configuration));
builder.Services.AddSingleton(Program.ResolveAuth(builder.Configuration, builder.Environment.IsDevelopment()));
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
app.MapGet("/assets/{**key}", async (string key, IAssetStore store, HttpContext context) =>
{
    var bytes = await store.Get(key);
    if (!bytes.IsOk || bytes.Value is null)
    {
        context.Response.StatusCode = 404;
        return;
    }

    context.Response.ContentType = assetContentTypes.TryGetContentType(key, out var contentType)
        ? contentType
        : "application/octet-stream";
    await context.Response.Body.WriteAsync(bytes.Value);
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

    public static IAuthVerifier ResolveAuth(IConfiguration configuration, bool isDevelopment)
    {
        var mode = Configured(configuration, "KEBAB_AUTH") ?? "static";
        if (mode.Equals("jwt", StringComparison.OrdinalIgnoreCase))
        {
            var secret = Configured(configuration, "KEBAB_JWT_SECRET")
                ?? throw new InvalidOperationException("JWT auth is selected but KEBAB_JWT_SECRET is not set.");
            var mapJson = Configured(configuration, "KEBAB_JWT_ROLE_MAP") ?? "{}";
            var map = JsonSerializer.Deserialize<Dictionary<string, string>>(mapJson)
                ?? throw new InvalidOperationException("KEBAB_JWT_ROLE_MAP is malformed.");
            return new JwtAuthVerifier(secret, Configured(configuration, "KEBAB_JWT_ROLES_CLAIM") ?? "roles", map);
        }

        var tokens = Configured(configuration, "KEBAB_DEV_TOKENS");
        if (tokens is null)
        {
            // The built-in dev-reader/dev-reviewer/dev-admin tokens are a
            // development convenience only. Outside Development, static mode
            // without an explicit token map must fail closed at startup.
            if (!isDevelopment)
            {
                throw new InvalidOperationException(
                    "Static auth is selected but KEBAB_DEV_TOKENS is not set. "
                    + "The built-in dev tokens are only available in the Development environment; "
                    + "configure KEBAB_DEV_TOKENS or switch KEBAB_AUTH to jwt.");
            }

            tokens = DevAccounts.TokenMap;
        }

        return new StaticTokenAuthVerifier(tokens);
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
        if (!bus.Equals("loopback", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"KEBAB_BUS={bus} is not supported yet. Use loopback (the default). "
                + "NATS/JetStream lands in a later slice.");
        }

        services.AddSingleton<IMessageBus, LoopbackMessageBus>();

        var repository = Configured(configuration, "KEBAB_REPOSITORY") ?? "memory";
        switch (repository.ToLowerInvariant())
        {
            case "mongodb":
                {
                    var url = Configured(configuration, "KEBAB_MONGO_URL") ?? "mongodb://localhost:27017";
                    var databaseName = Configured(configuration, "KEBAB_MONGO_DATABASE") ?? "kebab";
                    var database = new MongoClient(url).GetDatabase(databaseName);
                    services.AddSingleton(database);
                    services.AddHostedService<MongoIndexInitializer>();
                    services.AddSingleton(_ => new DataStores
                    {
                        Articles = new MongoArticleRepository(database),
                        Reviews = new MongoReviewRepository(database),
                        Verifications = new MongoVerificationRepository(database),
                        Bookmarks = new MongoBookmarkRepository(database),
                        Subscriptions = new MongoSubscriptionRepository(database),
                        Feedback = new MongoFeedbackRepository(database),
                        ArticleRequests = new MongoArticleRequestRepository(database),
                        Inbox = new MongoNotificationRepository(database),
                        Profiles = new MongoProfileRepository(database),
                        Helpfulness = new MongoHelpfulnessRepository(database),
                        Prints = new MongoPrintAuditRepository(database),
                    });
                    break;
                }
            case "sqlserver":
                {
                    var connection = Configured(configuration, "KEBAB_SQLSERVER_CONNECTION")
                        ?? throw new InvalidOperationException(
                            "KEBAB_REPOSITORY=sqlserver requires KEBAB_SQLSERVER_CONNECTION.");
                    services.AddSingleton(_ =>
                    {
                        var sql = SqlStores.Connect(connection);
                        return new DataStores
                        {
                            Articles = sql.Articles,
                            Reviews = sql.Reviews,
                            Verifications = sql.Verifications,
                            Bookmarks = sql.Bookmarks,
                            Subscriptions = sql.Subscriptions,
                            Feedback = sql.Feedback,
                            ArticleRequests = sql.ArticleRequests,
                            Inbox = sql.Inbox,
                            Profiles = sql.Profiles,
                            Helpfulness = sql.Helpfulness,
                            Prints = sql.Prints,
                        };
                    });
                    break;
                }
            case "memory":
                services.AddSingleton(_ => new DataStores
                {
                    Articles = new InMemoryArticleRepository(),
                    Reviews = new InMemoryReviewRepository(),
                    Verifications = new InMemoryVerificationRepository(),
                    Bookmarks = new InMemoryBookmarkRepository(),
                    Subscriptions = new InMemorySubscriptionRepository(),
                    Feedback = new InMemoryFeedbackRepository(),
                    ArticleRequests = new InMemoryArticleRequestRepository(),
                    Inbox = new InMemoryNotificationRepository(),
                    Profiles = new InMemoryProfileRepository(),
                    Helpfulness = new InMemoryHelpfulnessRepository(),
                    Prints = new InMemoryPrintAuditRepository(),
                });
                break;
            default:
                throw new InvalidOperationException(
                    $"KEBAB_REPOSITORY={repository} is not supported. Use memory, mongodb, or sqlserver.");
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
        services.AddSingleton<IEventPublisher, BusEventPublisher>();

        var assetDir = Configured(configuration, "KEBAB_ASSET_DIR");
        var assetBase = Configured(configuration, "KEBAB_ASSET_BASE_URL") ?? "/assets";
        var assetStore = Configured(configuration, "KEBAB_ASSET_STORE");
        switch ((assetStore ?? (assetDir is null ? "memory" : "filesystem")).ToLowerInvariant())
        {
            case "azure":
                {
                    var connection = Configured(configuration, "KEBAB_AZURE_BLOB_CONNECTION")
                        ?? throw new InvalidOperationException(
                            "KEBAB_ASSET_STORE=azure requires KEBAB_AZURE_BLOB_CONNECTION.");
                    var container = Configured(configuration, "KEBAB_AZURE_BLOB_CONTAINER") ?? "kebab-assets";
                    services.AddSingleton<IObjectStore>(_ => new AzureBlobObjectStore(connection, container));
                    break;
                }
            case "filesystem":
                if (assetDir is null)
                {
                    throw new InvalidOperationException(
                        "KEBAB_ASSET_STORE=filesystem requires KEBAB_ASSET_DIR.");
                }

                services.AddSingleton<IObjectStore>(_ =>
                    new AssetStoreObjectStore(new FileSystemAssetStore(assetDir, assetBase)));
                break;
            case "memory":
                services.AddSingleton<IObjectStore, MemoryObjectStore>();
                break;
            default:
                throw new InvalidOperationException(
                    $"KEBAB_ASSET_STORE={assetStore} is not supported. Use memory, filesystem, or azure.");
        }

        services.AddSingleton<IAssetStore>(provider =>
            new BusAssetStore(provider.GetRequiredService<IObjectStore>(), assetBase));
    }

    /// <summary>Reads a key treating an empty value as absent, so a test or an
    /// operator can blank a key to fall back to the built-in default.</summary>
    private static string? Configured(IConfiguration configuration, string key)
    {
        var value = configuration[key];
        return string.IsNullOrEmpty(value) ? null : value;
    }
}

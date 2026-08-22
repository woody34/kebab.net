using System.Text.Json;
using Kebab.Api;
using Kebab.Application;
using Kebab.Contract;
using Kebab.Domain;
using Kebab.Infrastructure.Assets;
using Kebab.Infrastructure.Auth;
using Kebab.Infrastructure.Memory;
using Kebab.Infrastructure.Mongo;
using Microsoft.AspNetCore.Http.Features;
using MongoDB.Driver;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddEnvironmentVariables();
LoadDotEnv(builder.Configuration);

builder.WebHost.ConfigureKestrel(options =>
{
    options.Limits.MaxRequestBodySize = IngestLimits.MaxRequestBytes;
});
builder.Services.Configure<FormOptions>(options =>
{
    options.MultipartBodyLengthLimit = IngestLimits.MaxRequestBytes;
});

builder.Services.AddControllers();
builder.Services.AddSingleton(ResolveTenant(builder.Configuration));
builder.Services.AddSingleton(ResolveRegistries(builder.Configuration));
builder.Services.AddSingleton(ResolveAuth(builder.Configuration));
builder.Services.AddSingleton(ResolveMergePolicy(builder.Configuration));
RegisterStores(builder.Services, builder.Configuration);
builder.Services.AddSingleton<IEventPublisher, MemoryEventPublisher>();
builder.Services.AddSingleton<IngestService>();
builder.Services.AddSingleton<VerificationService>();
builder.Services.AddSingleton<WorkflowService>();
builder.Services.AddSingleton<ReaderService>();
builder.Services.AddSingleton<RecordService>();

var app = builder.Build();
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapControllers();
app.MapGet("/assets/{**key}", async (string key, IAssetStore store, HttpContext context) =>
{
    var bytes = await store.Get(key);
    if (!bytes.IsOk || bytes.Value is null)
    {
        context.Response.StatusCode = 404;
        return;
    }

    context.Response.ContentType = "application/octet-stream";
    await context.Response.Body.WriteAsync(bytes.Value);
});
app.MapFallbackToFile("index.html");
app.Run();

public partial class Program
{
    public static void LoadDotEnv(IConfigurationBuilder configuration)
    {
        var directory = Directory.GetCurrentDirectory();
        while (directory is not null)
        {
            var path = Path.Combine(directory, ".env");
            if (File.Exists(path))
            {
                foreach (var line in File.ReadAllLines(path))
                {
                    var trimmed = line.Trim();
                    if (trimmed.Length == 0 || trimmed.StartsWith('#'))
                    {
                        continue;
                    }

                    var split = trimmed.Split('=', 2);
                    if (split.Length != 2)
                    {
                        throw new InvalidOperationException($"Malformed .env line: {trimmed}");
                    }

                    var key = split[0].Trim();
                    var value = split[1].Trim().Trim('\'').Trim('"');
                    if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(key)))
                    {
                        Environment.SetEnvironmentVariable(key, value);
                    }
                }

                configuration.AddInMemoryCollection(
                    Environment.GetEnvironmentVariables()
                        .Cast<System.Collections.DictionaryEntry>()
                        .ToDictionary(entry => (string)entry.Key, entry => (string?)entry.Value));
                return;
            }

            directory = Directory.GetParent(directory)?.FullName;
        }
    }

    public static TenantConfig ResolveTenant(IConfiguration configuration)
    {
        var tenant = TenantConfig.Default();
        var light = ThemeTokens.Merge(tenant.Theme.Light, configuration["KEBAB_TENANT_THEME_LIGHT"]);
        var dark = ThemeTokens.Merge(tenant.Theme.Dark, configuration["KEBAB_TENANT_THEME_DARK"]);
        if (!string.IsNullOrWhiteSpace(configuration["KEBAB_TENANT_THEME"]))
        {
            using var document = JsonDocument.Parse(configuration["KEBAB_TENANT_THEME"]!);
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

        return tenant with
        {
            AppTitle = configuration["KEBAB_TENANT_APP_TITLE"] ?? tenant.AppTitle,
            LogoText = configuration["KEBAB_TENANT_LOGO_TEXT"] ?? tenant.LogoText,
            DocIdPrefix = configuration["KEBAB_TENANT_DOC_ID_PREFIX"] ?? tenant.DocIdPrefix,
            SupportContact = configuration["KEBAB_TENANT_SUPPORT_CONTACT"] ?? tenant.SupportContact,
            Theme = new TenantTheme(light, dark),
        };
    }

    public static Registries ResolveRegistries(IConfiguration configuration) =>
        Registries.Load(
            configuration["KEBAB_NOTIFICATION_CATALOG"],
            configuration["KEBAB_STANDARDS_REGISTRY"]);

    public static IAuthVerifier ResolveAuth(IConfiguration configuration)
    {
        var mode = configuration["KEBAB_AUTH"] ?? "static";
        if (mode.Equals("jwt", StringComparison.OrdinalIgnoreCase))
        {
            var secret = configuration["KEBAB_JWT_SECRET"]
                ?? throw new InvalidOperationException("JWT auth is selected but KEBAB_JWT_SECRET is not set.");
            var mapJson = configuration["KEBAB_JWT_ROLE_MAP"] ?? "{}";
            var map = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(mapJson)
                ?? throw new InvalidOperationException("KEBAB_JWT_ROLE_MAP is malformed.");
            return new JwtAuthVerifier(secret, configuration["KEBAB_JWT_ROLES_CLAIM"] ?? "roles", map);
        }

        var tokens = configuration["KEBAB_DEV_TOKENS"]
            ?? """{"dev-reader":{"uid":"u1","name":"Rhea","roles":["Reader"]},"dev-reviewer":{"uid":"u2","name":"Rae","roles":["Reviewer"]},"dev-admin":{"uid":"u3","name":"Ada","roles":["Admin"]}}""";
        return new StaticTokenAuthVerifier(tokens);
    }

    public static MergePolicy ResolveMergePolicy(IConfiguration configuration)
    {
        var min = uint.TryParse(configuration["KEBAB_MERGE_MIN_APPROVALS"], out var parsed) ? parsed : 1u;
        if (min == 0)
        {
            min = 1;
        }

        var block = !bool.TryParse(configuration["KEBAB_MERGE_BLOCK_ON_CHANGES"], out var parsedBlock) || parsedBlock;
        return new MergePolicy(min, block);
    }

    public static void RegisterStores(IServiceCollection services, IConfiguration configuration)
    {
        var repository = configuration["KEBAB_REPOSITORY"] ?? "memory";
        if (repository.Equals("mongodb", StringComparison.OrdinalIgnoreCase))
        {
            var url = configuration["KEBAB_MONGO_URL"] ?? "mongodb://localhost:27017";
            var databaseName = configuration["KEBAB_MONGO_DATABASE"] ?? "kebab";
            var database = new MongoClient(url).GetDatabase(databaseName);
            services.AddSingleton(database);
            services.AddSingleton<IArticleRepository, MongoArticleRepository>();
            services.AddSingleton<IReviewRepository, MongoReviewRepository>();
            services.AddSingleton<IVerificationRepository, MongoVerificationRepository>();
            services.AddSingleton<IBookmarkRepository, MongoBookmarkRepository>();
            services.AddSingleton<ISubscriptionRepository, MongoSubscriptionRepository>();
            services.AddSingleton<IFeedbackRepository, MongoFeedbackRepository>();
            services.AddSingleton<IArticleRequestRepository, MongoArticleRequestRepository>();
            services.AddSingleton<INotificationRepository, MongoNotificationRepository>();
            services.AddSingleton<IProfileRepository, MongoProfileRepository>();
            services.AddSingleton<IHelpfulnessRepository, MongoHelpfulnessRepository>();
            services.AddSingleton<IPrintAuditRepository, MongoPrintAuditRepository>();
        }
        else
        {
            services.AddSingleton<IArticleRepository, InMemoryArticleRepository>();
            services.AddSingleton<IReviewRepository, InMemoryReviewRepository>();
            services.AddSingleton<IVerificationRepository, InMemoryVerificationRepository>();
            services.AddSingleton<IBookmarkRepository, InMemoryBookmarkRepository>();
            services.AddSingleton<ISubscriptionRepository, InMemorySubscriptionRepository>();
            services.AddSingleton<IFeedbackRepository, InMemoryFeedbackRepository>();
            services.AddSingleton<IArticleRequestRepository, InMemoryArticleRequestRepository>();
            services.AddSingleton<INotificationRepository, InMemoryNotificationRepository>();
            services.AddSingleton<IProfileRepository, InMemoryProfileRepository>();
            services.AddSingleton<IHelpfulnessRepository, InMemoryHelpfulnessRepository>();
            services.AddSingleton<IPrintAuditRepository, InMemoryPrintAuditRepository>();
        }

        var assetDir = configuration["KEBAB_ASSET_DIR"];
        var assetBase = configuration["KEBAB_ASSET_BASE_URL"] ?? "/assets";
        if (string.IsNullOrEmpty(assetDir))
        {
            services.AddSingleton<IAssetStore>(_ => new InMemoryAssetStore(assetBase));
        }
        else
        {
            services.AddSingleton<IAssetStore>(_ => new FileSystemAssetStore(assetDir, assetBase));
        }
    }
}

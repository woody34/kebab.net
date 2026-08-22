using System.Text.Json;

namespace Kebab.Contract;

public enum NotificationTiming
{
    Immediate,
    Digest,
}

public sealed record NotificationTemplate(string Name, string Purpose, NotificationTiming Timing);

public sealed class NotificationCatalog
{
    private readonly Dictionary<string, NotificationTemplate> _templates;

    public NotificationCatalog(Dictionary<string, NotificationTemplate> templates) =>
        _templates = templates;

    public bool IsKnownTemplate(string templateId) => _templates.ContainsKey(templateId);

    public NotificationTemplate? Template(string templateId) =>
        _templates.TryGetValue(templateId, out var template) ? template : null;

    public static NotificationCatalog FromJson(string json)
    {
        using var document = JsonDocument.Parse(json);
        var templates = new Dictionary<string, NotificationTemplate>(StringComparer.Ordinal);
        if (document.RootElement.TryGetProperty("templates", out var map))
        {
            foreach (var entry in map.EnumerateObject())
            {
                templates[entry.Name] = new NotificationTemplate(
                    entry.Value.GetProperty("name").GetString() ?? string.Empty,
                    entry.Value.GetProperty("purpose").GetString() ?? string.Empty,
                    entry.Value.GetProperty("timing").GetString() == "digest"
                        ? NotificationTiming.Digest
                        : NotificationTiming.Immediate);
            }
        }

        return new NotificationCatalog(templates);
    }
}

public sealed record StandardsProgram(
    string Id,
    string Body,
    string Program,
    string Edition,
    string? SourceUrl);

public enum ProvisionLevel
{
    Standard,
    Element,
    Section,
    Criterion,
}

public enum ProvisionStatus
{
    Current,
    Superseded,
}

public sealed record StandardsProvision(
    string Reference,
    string ProgramId,
    string ProvisionId,
    ProvisionLevel Level,
    string Title,
    string Summary,
    ProvisionStatus Status);

public sealed class StandardsRegistry
{
    private readonly Dictionary<string, StandardsProvision> _provisions;

    public StandardsRegistry(
        string disclaimer,
        IReadOnlyList<StandardsProgram> programs,
        Dictionary<string, StandardsProvision> provisions)
    {
        Disclaimer = disclaimer;
        Programs = programs;
        _provisions = provisions;
    }

    public string Disclaimer { get; }
    public IReadOnlyList<StandardsProgram> Programs { get; }

    public bool IsKnownReference(string reference) => _provisions.ContainsKey(reference);

    public StandardsProvision? Provision(string reference) =>
        _provisions.TryGetValue(reference, out var provision) ? provision : null;

    public static StandardsRegistry FromJson(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var disclaimer = root.GetProperty("disclaimer").GetString() ?? string.Empty;
        var programs = root.GetProperty("programs")
            .EnumerateArray()
            .Select(program => new StandardsProgram(
                program.GetProperty("id").GetString() ?? string.Empty,
                program.GetProperty("body").GetString() ?? string.Empty,
                program.GetProperty("program").GetString() ?? string.Empty,
                program.GetProperty("edition").GetString() ?? string.Empty,
                program.TryGetProperty("sourceUrl", out var url) ? url.GetString() : null))
            .ToList();
        var provisions = new Dictionary<string, StandardsProvision>(StringComparer.Ordinal);
        foreach (var provision in root.GetProperty("provisions").EnumerateArray())
        {
            var reference = provision.GetProperty("ref").GetString() ?? string.Empty;
            provisions[reference] = new StandardsProvision(
                reference,
                provision.GetProperty("programId").GetString() ?? string.Empty,
                provision.GetProperty("provisionId").GetString() ?? string.Empty,
                ParseLevel(provision.TryGetProperty("level", out var level) ? level.GetString() : null),
                provision.GetProperty("title").GetString() ?? string.Empty,
                provision.GetProperty("summary").GetString() ?? string.Empty,
                ParseStatus(provision.TryGetProperty("status", out var status) ? status.GetString() : null));
        }

        return new StandardsRegistry(disclaimer, programs, provisions);
    }

    private static ProvisionLevel ParseLevel(string? value) =>
        value switch
        {
            "standard" => ProvisionLevel.Standard,
            "element" => ProvisionLevel.Element,
            "section" => ProvisionLevel.Section,
            "criterion" => ProvisionLevel.Criterion,
            // Deliberate fallback: an unknown or missing level still yields a
            // usable provision rather than rejecting the whole registry.
            _ => ProvisionLevel.Standard,
        };

    private static ProvisionStatus ParseStatus(string? value) =>
        value switch
        {
            // Citing a superseded provision stays valid on purpose: superseded
            // entries exist so older citations keep a resolvable lineage, so the
            // validator's acceptance behavior must not depend on this status.
            "superseded" => ProvisionStatus.Superseded,
            // Deliberate fallback: unknown or missing statuses read as current.
            _ => ProvisionStatus.Current,
        };
}

public sealed record Registries(NotificationCatalog Notifications, StandardsRegistry Standards)
{
    private static readonly Lazy<Registries> BundledRegistries = new(() => Load(null, null));

    public static Registries Bundled() => BundledRegistries.Value;

    public static Registries Load(string? notificationCatalogPath, string? standardsRegistryPath) =>
        new(
            NotificationCatalog.FromJson(ReadJson(notificationCatalogPath, "notification-catalog.json")),
            StandardsRegistry.FromJson(ReadJson(standardsRegistryPath, "standards-registry.json")));

    private static string ReadJson(string? path, string embeddedFileName) =>
        path is null ? ReadEmbedded(embeddedFileName) : File.ReadAllText(path);

    private static string ReadEmbedded(string fileName)
    {
        var assembly = typeof(Registries).Assembly;
        var name = assembly.GetManifestResourceNames()
            .FirstOrDefault(candidate => candidate.EndsWith(fileName, StringComparison.Ordinal));
        if (name is null)
        {
            throw new InvalidOperationException($"Embedded registry {fileName} is missing.");
        }

        using var stream = assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Embedded registry {fileName} could not be opened.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}

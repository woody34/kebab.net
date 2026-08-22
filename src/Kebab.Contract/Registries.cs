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
                ProvisionLevel.Standard,
                provision.GetProperty("title").GetString() ?? string.Empty,
                provision.GetProperty("summary").GetString() ?? string.Empty,
                ProvisionStatus.Current);
        }

        return new StandardsRegistry(disclaimer, programs, provisions);
    }
}

public sealed record Registries(NotificationCatalog Notifications, StandardsRegistry Standards)
{
    public static Registries Bundled() =>
        new(NotificationCatalog.FromJson(ReadEmbedded("notification-catalog.json")),
            StandardsRegistry.FromJson(ReadEmbedded("standards-registry.json")));

    public static Registries Load(string? notificationCatalogPath, string? standardsRegistryPath)
    {
        var notifications = notificationCatalogPath is null
            ? NotificationCatalog.FromJson(ReadEmbedded("notification-catalog.json"))
            : NotificationCatalog.FromJson(File.ReadAllText(notificationCatalogPath));
        var standards = standardsRegistryPath is null
            ? StandardsRegistry.FromJson(ReadEmbedded("standards-registry.json"))
            : StandardsRegistry.FromJson(File.ReadAllText(standardsRegistryPath));
        return new Registries(notifications, standards);
    }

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

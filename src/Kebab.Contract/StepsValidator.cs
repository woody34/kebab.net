using System.Text.Json;

namespace Kebab.Contract;

public sealed class StepsValidationError(string message) : Exception(message)
{
    public string ErrorMessage => Message;
}

public static class StepsValidator
{
    private static readonly string[] Channels = ["email", "sms", "slack"];
    private static readonly string[] Claims = ["supports", "enables", "provides-evidence-for"];
    private static readonly string[] RequiredProvenance =
        ["adapterVersion", "argoVersion", "ttsEngine", "ttsModel", "voice"];

    private static readonly Lazy<Registries> Bundled = new(Registries.Bundled);

    public static ArticleStepsJson Validate(JsonElement input) => Validate(input, Bundled.Value);

    public static ArticleStepsJson Validate(JsonElement input, Registries registries)
    {
        if (input.ValueKind != JsonValueKind.Object)
        {
            throw new StepsValidationError("steps.json must be an object");
        }

        RequireArticleMetadata(input, registries);
        var steps = RequireSteps(input, registries);
        if (DeclaresNarratedVideo(input))
        {
            RequireNarrationAnchors(steps);
        }

        return Narrow(input);
    }

    private static void RequireArticleMetadata(JsonElement article, Registries registries)
    {
        RequireNonEmptyString(article, "title");
        RequireNonEmptyString(article, "audience");
        var slug = RequireSafePathComponent(article, "slug");
        RequireNonEmptyString(article, "category");
        RequireOptionalSafePathComponent(article, "featureFlag");
        RequireOptionalTagArray(article, "tags");
        RequireNonEmptyString(article, "version");
        RequireNonEmptyString(article, "lastReviewed");
        RequireNonEmptyString(article, "overview");
        RequireOptionalStringArray(article, "prerequisites");
        RequireOptionalString(article, "complianceNote");
        RequireOptionalString(article, "whatsNext");
        RequireOptionalString(article, "sourceRunId");
        RequireOptionalVideo(article, "video");
        RequireOptionalSlugArray(article, "relatedSlugs", slug);
        RequireOptionalStandards(article, "standards", registries.Standards);
    }

    private static JsonElement RequireSteps(JsonElement article, Registries registries)
    {
        if (!TryGet(article, "steps", out var steps)
            || steps.ValueKind != JsonValueKind.Array
            || steps.GetArrayLength() == 0)
        {
            throw new StepsValidationError("Field \"steps\" must be a non-empty array");
        }

        var seenPayloads = new HashSet<string>(StringComparer.Ordinal);
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        var index = 0;
        foreach (var step in steps.EnumerateArray())
        {
            if (step.ValueKind != JsonValueKind.Object)
            {
                throw new StepsValidationError($"Step {index} must be an object");
            }

            RequireStepIdentity(step, index, seenIds);
            RequireStepContent(step, index);
            RequireOptionalNotifications(
                step,
                $"steps[{index}].notifications",
                seenPayloads,
                registries.Notifications);
            RequireOptionalStandards(step, $"steps[{index}].standards", registries.Standards);
            index++;
        }

        return steps;
    }

    private static void RequireStepIdentity(JsonElement step, int index, HashSet<string> seen)
    {
        var stepId = RequireOptionalSafePathComponent(step, $"steps[{index}].id", "id");
        if (stepId is null)
        {
            return;
        }

        if (!seen.Add(stepId))
        {
            throw new StepsValidationError($"Field \"steps[{index}].id\" duplicates \"{stepId}\"");
        }
    }

    private static void RequireStepContent(JsonElement step, int index)
    {
        RequireNonEmptyString(step, $"steps[{index}].label", "label");
        RequireSafePathComponent(step, $"steps[{index}].screenshotFilename", "screenshotFilename");
        RequireOptionalString(step, $"steps[{index}].caption", "caption");
        RequireOptionalString(step, $"steps[{index}].narration", "narration");
        RequireOptionalString(step, $"steps[{index}].complianceNote", "complianceNote");
        RequireOptionalNonNegativeNumber(step, $"steps[{index}].startMs", "startMs");
    }

    private static void RequireNarrationAnchors(JsonElement steps)
    {
        var index = 0;
        foreach (var step in steps.EnumerateArray())
        {
            RequireNonEmptyString(step, $"steps[{index}].narration", "narration");
            if (!TryGet(step, "startMs", out var startMs) || startMs.ValueKind != JsonValueKind.Number)
            {
                throw new StepsValidationError($"Field \"steps[{index}].startMs\" is required for narrated video");
            }

            index++;
        }
    }

    private static string RequireNonEmptyString(JsonElement parent, string field, string? key = null)
    {
        if (AsNonEmptyString(parent, key ?? field) is { } text)
        {
            return text;
        }

        throw new StepsValidationError($"Field \"{field}\" must be a non-empty string");
    }

    private static string RequireSafePathComponent(JsonElement parent, string field, string? key = null)
    {
        var text = RequireNonEmptyString(parent, field, key);
        return RequireSafePathText(text, field);
    }

    private static string RequireSafePathValue(JsonElement value, string field)
    {
        var text = AsNonEmptyString(value)
            ?? throw new StepsValidationError($"Field \"{field}\" must be a non-empty string");
        return RequireSafePathText(text, field);
    }

    private static string RequireSafePathText(string text, string field)
    {
        if (!IsSafePathComponent(text))
        {
            throw new StepsValidationError(
                $"Field \"{field}\" must contain only letters, digits, '.', '_', or '-'");
        }

        return text;
    }

    private static string? RequireOptionalSafePathComponent(JsonElement parent, string field, string? key = null)
    {
        if (!TryGet(parent, key ?? field, out _))
        {
            return null;
        }

        return RequireSafePathComponent(parent, field, key);
    }

    private static void RequireOptionalString(JsonElement parent, string field, string? key = null)
    {
        if (!TryGet(parent, key ?? field, out _))
        {
            return;
        }

        if (AsNonEmptyString(parent, key ?? field) is null)
        {
            throw new StepsValidationError($"Field \"{field}\" must be a non-empty string when present");
        }
    }

    private static void RequireOptionalBoolean(JsonElement parent, string field, string? key = null)
    {
        if (!TryGet(parent, key ?? field, out var value))
        {
            return;
        }

        if (value.ValueKind is not JsonValueKind.True and not JsonValueKind.False)
        {
            throw new StepsValidationError($"Field \"{field}\" must be a boolean when present");
        }
    }

    private static void RequireOptionalNonNegativeNumber(JsonElement parent, string field, string? key = null)
    {
        if (!TryGet(parent, key ?? field, out var value))
        {
            return;
        }

        var valid = value.ValueKind == JsonValueKind.Number
            && value.TryGetDouble(out var number)
            && double.IsFinite(number)
            && number >= 0;
        if (!valid)
        {
            throw new StepsValidationError($"Field \"{field}\" must be a finite number >= 0 when present");
        }
    }

    private static void RequireOptionalStringArray(JsonElement parent, string field)
    {
        if (!TryGet(parent, field, out var value))
        {
            return;
        }

        var allNonEmpty = value.ValueKind == JsonValueKind.Array
            && value.EnumerateArray().All(item => AsNonEmptyString(item) is not null);
        if (!allNonEmpty)
        {
            throw new StepsValidationError(
                $"Field \"{field}\" must be an array of non-empty strings when present");
        }
    }

    private static void RequireOptionalTagArray(JsonElement parent, string field)
    {
        if (!TryGet(parent, field, out var value))
        {
            return;
        }

        if (value.ValueKind != JsonValueKind.Array)
        {
            throw new StepsValidationError($"Field \"{field}\" must be an array when present");
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var index = 0;
        foreach (var item in value.EnumerateArray())
        {
            var entryField = $"{field}[{index}]";
            var tag = RequireSafePathValue(item, entryField);
            if (!seen.Add(tag))
            {
                throw new StepsValidationError($"Field \"{entryField}\" duplicates tag \"{tag}\"");
            }

            index++;
        }
    }

    private static void RequireOptionalSlugArray(JsonElement parent, string field, string ownSlug)
    {
        if (!TryGet(parent, field, out var value))
        {
            return;
        }

        if (value.ValueKind != JsonValueKind.Array)
        {
            throw new StepsValidationError($"Field \"{field}\" must be an array of slugs when present");
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var index = 0;
        foreach (var item in value.EnumerateArray())
        {
            var entryField = $"{field}[{index}]";
            var slug = RequireSafePathValue(item, entryField);
            if (slug == ownSlug)
            {
                throw new StepsValidationError(
                    $"Field \"{entryField}\" must not reference the article's own slug");
            }

            if (!seen.Add(slug))
            {
                throw new StepsValidationError($"Field \"{entryField}\" duplicates slug \"{slug}\"");
            }

            index++;
        }
    }

    private static void RequireOptionalNotifications(
        JsonElement parent,
        string field,
        HashSet<string> seenPayloads,
        NotificationCatalog catalog)
    {
        if (!TryGet(parent, "notifications", out var value))
        {
            return;
        }

        RequireArray(value, field);
        var index = 0;
        foreach (var entry in value.EnumerateArray())
        {
            RequireNotification(entry, $"{field}[{index}]", seenPayloads, catalog);
            index++;
        }
    }

    private static void RequireNotification(
        JsonElement value,
        string entryField,
        HashSet<string> seenPayloads,
        NotificationCatalog catalog)
    {
        if (value.ValueKind != JsonValueKind.Object)
        {
            throw new StepsValidationError($"Field \"{entryField}\" must be an object");
        }

        var channel = RequireNonEmptyString(value, $"{entryField}.channel", "channel");
        if (!Channels.Contains(channel))
        {
            throw new StepsValidationError(
                $"Field \"{entryField}.channel\" must be one of: email, sms, slack");
        }

        if (channel == "email")
        {
            var templateId = RequireNonEmptyString(value, $"{entryField}.templateId", "templateId");
            if (!catalog.IsKnownTemplate(templateId))
            {
                throw new StepsValidationError(
                    $"Field \"{entryField}.templateId\" names \"{templateId}\", which is not in the notification catalog — add it (with reader-facing copy) before capturing");
            }
        }
        else
        {
            RequireOptionalString(value, $"{entryField}.templateId", "templateId");
        }

        RequireOptionalString(value, $"{entryField}.subject", "subject");
        var recipient = RequireNonEmptyString(value, $"{entryField}.recipientRole", "recipientRole");
        if (recipient.Contains('@'))
        {
            throw new StepsValidationError(
                $"Field \"{entryField}.recipientRole\" must be a role description, not an email address");
        }

        var payload = RequireSafePathComponent(value, $"{entryField}.payloadFilename", "payloadFilename");
        if (!seenPayloads.Add(payload))
        {
            throw new StepsValidationError(
                $"Field \"{entryField}.payloadFilename\" duplicates \"{payload}\"");
        }
    }

    private static void RequireOptionalStandards(JsonElement parent, string field, StandardsRegistry registry)
    {
        var key = field.Contains('.', StringComparison.Ordinal) || field.Contains('[', StringComparison.Ordinal)
            ? "standards"
            : field;
        if (!TryGet(parent, key, out var value))
        {
            return;
        }

        RequireArray(value, field);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var index = 0;
        foreach (var entry in value.EnumerateArray())
        {
            RequireCitation(entry, $"{field}[{index}]", seen, registry);
            index++;
        }
    }

    private static void RequireCitation(
        JsonElement value,
        string entryField,
        HashSet<string> seen,
        StandardsRegistry registry)
    {
        if (value.ValueKind != JsonValueKind.Object)
        {
            throw new StepsValidationError($"Field \"{entryField}\" must be an object");
        }

        var reference = RequireNonEmptyString(value, $"{entryField}.ref", "ref");
        if (!IsProvisionReference(reference))
        {
            throw new StepsValidationError(
                $"Field \"{entryField}.ref\" must be \"<programId>:<provisionId>\" (kebab program id, compact provision id)");
        }

        if (!registry.IsKnownReference(reference))
        {
            throw new StepsValidationError(
                $"Field \"{entryField}.ref\" names \"{reference}\", which is not in the standards registry — register the provision (program + edition + paraphrased summary) before citing it");
        }

        if (!seen.Add(reference))
        {
            throw new StepsValidationError($"Field \"{entryField}.ref\" duplicates \"{reference}\"");
        }

        var claim = RequireNonEmptyString(value, $"{entryField}.claim", "claim");
        if (!Claims.Contains(claim))
        {
            throw new StepsValidationError(
                $"Field \"{entryField}.claim\" must be one of: supports, enables, provides-evidence-for");
        }

        RequireOptionalString(value, $"{entryField}.note", "note");
    }

    private static void RequireOptionalVideo(JsonElement parent, string field)
    {
        if (!TryGet(parent, field, out var value))
        {
            return;
        }

        if (value.ValueKind != JsonValueKind.Object)
        {
            throw new StepsValidationError($"Field \"{field}\" must be an object when present");
        }

        RequireSafePathComponent(value, $"{field}.filename", "filename");
        RequireOptionalString(value, $"{field}.caption", "caption");
        RequireOptionalBoolean(value, $"{field}.narrated", "narrated");
        RequireOptionalSafePathComponent(value, $"{field}.captionsFilename", "captionsFilename");
        RequireOptionalString(value, $"{field}.captionsLanguage", "captionsLanguage");
        RequireOptionalString(value, $"{field}.captionsLabel", "captionsLabel");
        RequireNarratedFlagForMetadata(value, field);
        if (!TryGet(value, "narrated", out var narrated) || narrated.ValueKind != JsonValueKind.True)
        {
            return;
        }

        RequireCaptionsTrack(value, field);
        RequireProvenance(value, field);
    }

    private static void RequireNarratedFlagForMetadata(JsonElement video, string field)
    {
        var hasMetadata = new[] { "captionsFilename", "captionsLanguage", "captionsLabel", "provenance" }
            .Any(key => video.TryGetProperty(key, out _));
        if (hasMetadata
            && (!TryGet(video, "narrated", out var narrated) || narrated.ValueKind != JsonValueKind.True))
        {
            throw new StepsValidationError(
                $"Field \"{field}.narrated\" must be true when narrated metadata is present");
        }
    }

    private static void RequireCaptionsTrack(JsonElement video, string field)
    {
        var captions = RequireOptionalSafePathComponent(video, $"{field}.captionsFilename", "captionsFilename");
        if (captions is null || !captions.EndsWith(".vtt", StringComparison.OrdinalIgnoreCase))
        {
            throw new StepsValidationError(
                $"Field \"{field}.captionsFilename\" must name a .vtt file for narrated video");
        }

        var language = RequireNonEmptyString(video, $"{field}.captionsLanguage", "captionsLanguage");
        if (!IsLanguageTag(language))
        {
            throw new StepsValidationError($"Field \"{field}.captionsLanguage\" must be a BCP-47 language tag");
        }

        RequireNonEmptyString(video, $"{field}.captionsLabel", "captionsLabel");
    }

    private static void RequireProvenance(JsonElement video, string field)
    {
        if (!TryGet(video, "provenance", out var provenance) || provenance.ValueKind != JsonValueKind.Object)
        {
            throw new StepsValidationError($"Field \"{field}.provenance\" must be an object for narrated video");
        }

        foreach (var key in RequiredProvenance)
        {
            RequireNonEmptyString(provenance, $"{field}.provenance.{key}", key);
        }

        if (TryGet(provenance, "ttsModelRevision", out _))
        {
            var revision = RequireNonEmptyString(
                provenance,
                $"{field}.provenance.ttsModelRevision",
                "ttsModelRevision");
            if (!IsLowercaseHex(revision, 40))
            {
                throw new StepsValidationError(
                    $"Field \"{field}.provenance.ttsModelRevision\" must be a lowercase 40-character commit digest");
            }
        }

        RequireSafePathComponent(provenance, $"{field}.provenance.sourceFilename", "sourceFilename");
        var sha = RequireNonEmptyString(provenance, $"{field}.provenance.sourceSha256", "sourceSha256");
        if (!IsLowercaseHex(sha, 64))
        {
            throw new StepsValidationError(
                $"Field \"{field}.provenance.sourceSha256\" must be a lowercase SHA-256 digest");
        }
    }

    private static bool DeclaresNarratedVideo(JsonElement article) =>
        TryGet(article, "video", out var video)
        && video.ValueKind == JsonValueKind.Object
        && TryGet(video, "narrated", out var narrated)
        && narrated.ValueKind == JsonValueKind.True;

    private static void RequireArray(JsonElement value, string field)
    {
        if (value.ValueKind != JsonValueKind.Array)
        {
            throw new StepsValidationError($"Field \"{field}\" must be an array when present");
        }
    }

    private static bool IsSafePathComponent(string text) =>
        text.Length > 0 && text.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-');

    private static bool IsProvisionReference(string text)
    {
        var colon = text.IndexOf(':');
        if (colon <= 0 || colon == text.Length - 1)
        {
            return false;
        }

        var program = text[..colon];
        var provision = text[(colon + 1)..];
        return program.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-')
            && provision.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '(' or ')' or '-');
    }

    private static bool IsLanguageTag(string text)
    {
        var subtags = text.Split('-');
        var primary = subtags[0];
        var primaryOk = primary.Length is >= 2 and <= 3 && primary.All(char.IsAsciiLetter);
        return primaryOk
            && subtags.Skip(1).All(subtag =>
                subtag.Length is >= 2 and <= 8 && subtag.All(char.IsAsciiLetterOrDigit));
    }

    private static bool IsLowercaseHex(string text, int length) =>
        text.Length == length && text.All(c => char.IsAsciiDigit(c) || c is >= 'a' and <= 'f');

    private static string? AsNonEmptyString(JsonElement parent, string key)
    {
        if (!TryGet(parent, key, out var value))
        {
            return null;
        }

        return AsNonEmptyString(value);
    }

    private static string? AsNonEmptyString(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var text = value.GetString();
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }

    private static bool TryGet(JsonElement parent, string key, out JsonElement value) =>
        parent.TryGetProperty(key, out value);

    private static ArticleStepsJson Narrow(JsonElement input)
    {
        try
        {
            return ParseArticle(input);
        }
        catch (Exception error)
        {
            throw new StepsValidationError($"steps.json does not match the contract: {error.Message}");
        }
    }

    private static ArticleStepsJson ParseArticle(JsonElement input)
    {
        string? Opt(string name) =>
            TryGet(input, name, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;

        IReadOnlyList<string>? OptStrings(string name) =>
            TryGet(input, name, out var value) && value.ValueKind == JsonValueKind.Array
                ? value.EnumerateArray().Select(item => item.GetString() ?? string.Empty).ToList()
                : null;

        return new ArticleStepsJson(
            input.GetProperty("title").GetString() ?? string.Empty,
            input.GetProperty("audience").GetString() ?? string.Empty,
            input.GetProperty("slug").GetString() ?? string.Empty,
            input.GetProperty("category").GetString() ?? string.Empty,
            Opt("featureFlag"),
            OptStrings("tags"),
            input.GetProperty("version").GetString() ?? string.Empty,
            input.GetProperty("lastReviewed").GetString() ?? string.Empty,
            input.GetProperty("overview").GetString() ?? string.Empty,
            OptStrings("prerequisites"),
            Opt("complianceNote"),
            Opt("whatsNext"),
            Opt("sourceRunId"),
            TryGet(input, "video", out var video) ? ParseVideo(video) : null,
            OptStrings("relatedSlugs"),
            TryGet(input, "standards", out var standards) ? ParseCitations(standards) : null,
            input.GetProperty("steps").EnumerateArray().Select(ParseStep).ToList());
    }

    private static ArticleVideo ParseVideo(JsonElement video)
    {
        string? Opt(string name) =>
            TryGet(video, name, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;

        bool? narrated = TryGet(video, "narrated", out var flag)
            ? flag.ValueKind == JsonValueKind.True
            : null;
        if (TryGet(video, "narrated", out var present) && present.ValueKind == JsonValueKind.False)
        {
            narrated = false;
        }

        ArticleVideoProvenance? provenance = null;
        if (TryGet(video, "provenance", out var prov) && prov.ValueKind == JsonValueKind.Object)
        {
            provenance = new ArticleVideoProvenance(
                prov.GetProperty("adapterVersion").GetString() ?? string.Empty,
                prov.GetProperty("argoVersion").GetString() ?? string.Empty,
                prov.GetProperty("ttsEngine").GetString() ?? string.Empty,
                prov.GetProperty("ttsModel").GetString() ?? string.Empty,
                TryGet(prov, "ttsModelRevision", out var rev) ? rev.GetString() : null,
                prov.GetProperty("voice").GetString() ?? string.Empty,
                prov.GetProperty("sourceFilename").GetString() ?? string.Empty,
                prov.GetProperty("sourceSha256").GetString() ?? string.Empty);
        }

        return new ArticleVideo(
            video.GetProperty("filename").GetString() ?? string.Empty,
            Opt("caption"),
            narrated,
            Opt("captionsFilename"),
            Opt("captionsLanguage"),
            Opt("captionsLabel"),
            provenance);
    }

    private static ArticleStep ParseStep(JsonElement step)
    {
        string? Opt(string name) =>
            TryGet(step, name, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;

        double? startMs = TryGet(step, "startMs", out var start) && start.ValueKind == JsonValueKind.Number
            ? start.GetDouble()
            : null;

        IReadOnlyList<StepNotification>? notifications = null;
        if (TryGet(step, "notifications", out var notes) && notes.ValueKind == JsonValueKind.Array)
        {
            notifications = notes.EnumerateArray().Select(note => new StepNotification(
                note.GetProperty("channel").GetString() ?? string.Empty,
                TryGet(note, "templateId", out var template) ? template.GetString() : null,
                TryGet(note, "subject", out var subject) ? subject.GetString() : null,
                note.GetProperty("recipientRole").GetString() ?? string.Empty,
                note.GetProperty("payloadFilename").GetString() ?? string.Empty)).ToList();
        }

        IReadOnlyList<StandardCitation>? standards = null;
        if (TryGet(step, "standards", out var citations))
        {
            standards = ParseCitations(citations);
        }

        return new ArticleStep(
            Opt("id"),
            step.GetProperty("label").GetString() ?? string.Empty,
            step.GetProperty("screenshotFilename").GetString() ?? string.Empty,
            Opt("caption"),
            Opt("narration"),
            Opt("complianceNote"),
            startMs,
            notifications,
            standards);
    }

    private static List<StandardCitation> ParseCitations(JsonElement citations) =>
        citations.EnumerateArray().Select(citation => new StandardCitation(
            citation.GetProperty("ref").GetString() ?? string.Empty,
            citation.GetProperty("claim").GetString() switch
            {
                "enables" => CitationClaim.Enables,
                "provides-evidence-for" => CitationClaim.ProvidesEvidenceFor,
                _ => CitationClaim.Supports,
            },
            TryGet(citation, "note", out var note) ? note.GetString() : null)).ToList();
}

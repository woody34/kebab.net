using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Kebab.Contract;

/// <summary>
/// Rendering options. <c>OmitUnresolvedMedia</c> names media whose bytes were
/// never supplied as missing, rather than pointing at the base path and hoping;
/// a caller storing the body for later HTTP delivery wants that, because the
/// guessed URL would 404 and render as a broken image.
/// </summary>
public sealed record BuildArticleOptions(
    string? ImageBasePath = null,
    string? VideoBasePath = null,
    string? StandardsDisclaimer = null,
    bool OmitUnresolvedMedia = false);

public static class ArticleBodyBuilder
{
    /// <summary>
    /// Portable form: a body rendered outside the app sits next to an
    /// <c>_images</c> folder. Callers that serve bodies over HTTP instead —
    /// where that relative path resolves to a route nobody owns — set
    /// <see cref="BuildArticleOptions.OmitUnresolvedMedia"/>.
    /// </summary>
    private const string DefaultImageBasePath = "./_images";
    private const string NotificationsIntro =
        "## Notifications\n\nThis workflow sends the following notifications automatically. Recipients are shown as roles; each message is shown at the step that triggers it.";

    private static readonly JsonSerializerOptions FenceSerializerOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string Build(
        ArticleStepsJson article,
        IReadOnlyDictionary<string, string> assetUrls,
        BuildArticleOptions? options = null)
    {
        options ??= new BuildArticleOptions();
        var imageBase = options.OmitUnresolvedMedia
            ? options.ImageBasePath
            : options.ImageBasePath ?? DefaultImageBasePath;
        var videoBase = options.OmitUnresolvedMedia
            ? options.VideoBasePath
            : options.VideoBasePath ?? imageBase;
        var resolver = new AssetResolver(EncodeUriComponent(article.Slug), imageBase, videoBase, assetUrls);

        var sections = new List<string>
        {
            $"# {article.Title}",
            $"**Audience:** {article.Audience}",
            "---",
            $"## Overview\n\n{article.Overview}",
        };

        if (article.Video is { } video)
        {
            sections.Add(Walkthrough(video, article.Steps, resolver));
        }

        if (Prerequisites(article) is { } prerequisites)
        {
            sections.Add(prerequisites);
        }

        sections.Add("## Steps");
        sections.AddRange(article.Steps.Select((step, index) => StepSection(step, index + 1, resolver)));

        if (Notifications(article.Steps) is { } notifications)
        {
            sections.Add(notifications);
        }

        if (Present(article.ComplianceNote) is { } note)
        {
            sections.Add($"## Compliance note\n\n{Blockquote(note)}");
        }

        if (Standards(article, options) is { } standards)
        {
            sections.Add(standards);
        }

        if (Present(article.WhatsNext) is { } next)
        {
            sections.Add($"## What's next\n\n{next}");
        }

        return string.Join("\n\n", sections) + "\n";
    }

    private static string Walkthrough(
        ArticleVideo video,
        IReadOnlyList<ArticleStep> steps,
        AssetResolver resolver)
    {
        var parts = new List<string> { "## Walkthrough" };
        if (Present(video.Caption) is { } caption)
        {
            parts.Add(caption);
        }

        parts.Add(resolver.VideoUrl(video.Filename) is { } src
            ? VideoFence(src, video.Caption, Captions(video, resolver), steps)
            : MissingMediaFence(video.Filename, video.Caption ?? "Walkthrough"));
        return string.Join("\n\n", parts);
    }

    private static CaptionsTrack? Captions(ArticleVideo video, AssetResolver resolver)
    {
        if (video.Narrated != true)
        {
            return null;
        }

        var filename = Present(video.CaptionsFilename);
        var language = Present(video.CaptionsLanguage);
        var label = Present(video.CaptionsLabel);
        if (filename is null || language is null || label is null)
        {
            return null;
        }

        return resolver.VideoUrl(filename) is { } src
            ? new CaptionsTrack(src, language, label)
            : null;
    }

    private static string? Prerequisites(ArticleStepsJson article)
    {
        if (article.Prerequisites is not { Count: > 0 } items)
        {
            return null;
        }

        var bullets = string.Join("\n", items.Select(item => $"- {item}"));
        return $"## Prerequisites\n\n{bullets}";
    }

    private static string StepSection(ArticleStep step, int number, AssetResolver resolver)
    {
        var parts = new List<string> { $"### Step {number}: {step.Label}" };
        if (Present(step.Caption) is { } caption)
        {
            parts.Add(caption);
        }

        parts.Add(resolver.ImageUrl(step.ScreenshotFilename) is { } imageUrl
            ? $"![{EscapeAlt(step.Label)}]({imageUrl})"
            : MissingMediaFence(step.ScreenshotFilename, step.Label));
        if (Present(step.ComplianceNote) is { } note)
        {
            parts.Add(Blockquote($"**Compliance note:** {note}"));
        }

        foreach (var notification in step.Notifications ?? [])
        {
            parts.Add(NotificationFence(notification));
        }

        if (step.Standards is { Count: > 0 } citations)
        {
            parts.Add(StandardsFence("step", citations));
        }

        return string.Join("\n\n", parts);
    }

    private static string? Notifications(IReadOnlyList<ArticleStep> steps)
    {
        if (!steps.Any(step => step.Notifications is { Count: > 0 }))
        {
            return null;
        }

        var rows = new List<string>
        {
            "| Step | Channel | Message | Recipient |",
            "| --- | --- | --- | --- |",
        };
        for (var index = 0; index < steps.Count; index++)
        {
            foreach (var notification in steps[index].Notifications ?? [])
            {
                rows.Add(
                    $"| {index + 1} | {ChannelVocabulary.Label(notification.Channel)} | {MessageCell(notification)} | {EscapeCell(notification.RecipientRole)} |");
            }
        }

        return $"{NotificationsIntro}\n\n{string.Join("\n", rows)}";
    }

    private static string MessageCell(StepNotification notification) =>
        notification.Channel switch
        {
            ChannelVocabulary.Email =>
                EscapeCell(Present(notification.Subject) ?? Present(notification.TemplateId) ?? "Email"),
            ChannelVocabulary.Sms => "Text message",
            ChannelVocabulary.Slack => "Slack message",
            _ => EscapeCell(notification.Channel),
        };

    private static string? Standards(ArticleStepsJson article, BuildArticleOptions options)
    {
        var articleCitations = article.Standards ?? [];
        var hasStepCitations = article.Steps.Any(step => step.Standards is { Count: > 0 });
        if (articleCitations.Count == 0 && !hasStepCitations)
        {
            return null;
        }

        var parts = new List<string> { "## Compliance standards" };
        if (articleCitations.Count > 0)
        {
            parts.Add(StandardsFence("article", articleCitations));
        }

        var disclaimer = options.StandardsDisclaimer ?? Registries.Bundled().Standards.Disclaimer;
        parts.Add($"_{disclaimer}_");
        return string.Join("\n\n", parts);
    }

    private static string VideoFence(
        string src,
        string? caption,
        CaptionsTrack? captions,
        IReadOnlyList<ArticleStep> steps)
    {
        var node = new JsonObject
        {
            ["src"] = src,
            ["caption"] = caption,
            ["download"] = "Download the walkthrough",
        };
        if (captions is not null)
        {
            node["narrated"] = true;
            node["captions"] = new JsonObject
            {
                ["src"] = captions.Src,
                ["language"] = captions.Language,
                ["label"] = captions.Label,
                ["default"] = true,
            };
        }

        var chapters = new JsonArray();
        foreach (var step in steps)
        {
            if (step.StartMs is not { } startMs)
            {
                continue;
            }

            chapters.Add(new JsonObject
            {
                ["label"] = step.Label,
                ["startSec"] = Seconds(startMs),
            });
        }

        if (chapters.Count > 0)
        {
            node["chapters"] = chapters;
        }

        return Fence("clio-video", node);
    }

    /// <summary>
    /// A referenced screenshot or video whose bytes never arrived. Naming it in
    /// the body keeps the gap visible to a reviewer — the alternative, a URL
    /// pointing at nothing, renders as a broken image and reads as a bug in the
    /// reader rather than a hole in the source material.
    /// </summary>
    private static string MissingMediaFence(string filename, string label) =>
        Fence("clio-missing-media", new JsonObject
        {
            ["filename"] = filename,
            ["label"] = label,
        });

    private static string NotificationFence(StepNotification notification)
    {
        var node = new JsonObject { ["channel"] = notification.Channel };
        if (Present(notification.TemplateId) is { } template)
        {
            node["templateId"] = template;
        }

        if (Present(notification.Subject) is { } subject)
        {
            node["subject"] = subject;
        }

        node["recipientRole"] = notification.RecipientRole;
        node["ref"] = notification.PayloadFilename;
        return Fence("clio-notification", node);
    }

    private static string StandardsFence(string scope, IReadOnlyList<CitationJson> citations)
    {
        var list = new JsonArray();
        foreach (var citation in citations)
        {
            var entry = new JsonObject
            {
                ["ref"] = citation.Reference,
                ["claim"] = citation.Claim.Wire(),
            };
            if (Present(citation.Note) is { } note)
            {
                entry["note"] = note;
            }

            list.Add(entry);
        }

        return Fence("clio-standards", new JsonObject { ["scope"] = scope, ["citations"] = list });
    }

    private static JsonValue Seconds(double startMs)
    {
        var seconds = startMs / 1000.0;
        if (seconds == Math.Truncate(seconds) && Math.Abs(seconds) < 9_007_199_254_740_992.0)
        {
            return JsonValue.Create((long)seconds);
        }

        return JsonValue.Create(seconds);
    }

    private static string Fence(string language, JsonNode node) =>
        $"```{language}\n{node.ToJsonString(FenceSerializerOptions)}\n```";

    private static string EncodeUriComponent(string text)
    {
        var builder = new StringBuilder();
        Span<byte> utf8 = stackalloc byte[4];
        foreach (var rune in text.EnumerateRunes())
        {
            var ascii = (char)rune.Value;
            if (rune.IsAscii
                && (char.IsAsciiLetterOrDigit(ascii) || ascii is '-' or '_' or '.' or '!' or '~' or '*' or '\'' or '(' or ')'))
            {
                builder.Append(ascii);
                continue;
            }

            // Encode the whole code point, as JS encodeURIComponent does: encoding
            // UTF-16 halves one at a time would corrupt anything outside the BMP.
            var written = rune.EncodeToUtf8(utf8);
            for (var index = 0; index < written; index++)
            {
                builder.Append('%');
                builder.Append(utf8[index].ToString("X2", CultureInfo.InvariantCulture));
            }
        }

        return builder.ToString();
    }

    private static string EscapeAlt(string text)
    {
        var builder = new StringBuilder();
        foreach (var character in text)
        {
            if (character is '\\' or '[' or ']')
            {
                builder.Append('\\');
            }

            builder.Append(character);
        }

        return builder.ToString();
    }

    private static string EscapeCell(string text) =>
        text.Replace("\r\n", " ", StringComparison.Ordinal)
            .Replace('\n', ' ')
            .Replace('\r', ' ')
            .Replace("|", "\\|", StringComparison.Ordinal);

    private static string Blockquote(string text) =>
        string.Join("\n", text.Split('\n').Select(line => $"> {line}"));

    private static string? Present(string? value) =>
        string.IsNullOrEmpty(value) ? null : value;

    private sealed record CaptionsTrack(string Src, string Language, string Label);

    private sealed class AssetResolver(
        string slugSegment,
        string? imageBasePath,
        string? videoBasePath,
        IReadOnlyDictionary<string, string> assetUrls)
    {
        public string? ImageUrl(string filename) => Url(filename, imageBasePath);

        public string? VideoUrl(string filename) => Url(filename, videoBasePath);

        private string? Url(string filename, string? basePath) =>
            assetUrls.TryGetValue(filename, out var overrideUrl)
                ? overrideUrl
                : basePath is null
                    ? null
                    : $"{basePath}/{slugSegment}/{EncodeUriComponent(filename)}";
    }
}

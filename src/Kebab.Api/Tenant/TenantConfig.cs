using System.Text.Json;

namespace Kebab.Api;

public sealed record ThemeTokens(
    string Bg,
    string Card,
    string Line,
    string LineSoft,
    string LineStrong,
    string Ink,
    string Body,
    string Ink2,
    string Muted,
    string Accent,
    string AccentInk,
    string AccentHover,
    string Link,
    string Tint,
    string Hover,
    string StripeA,
    string StripeB,
    string StripeC,
    string StripeD,
    string ChipReviewInk,
    string Amber,
    string Magenta,
    string Overlay,
    string Chrome,
    string ChromeInk)
{
    public static ThemeTokens Light() =>
        new(
            "#f4f4f5", "#ffffff", "rgba(21,62,105,0.12)", "rgba(21,62,105,0.07)", "rgba(21,62,105,0.17)",
            "#22303f", "#434343", "#52606d", "#6f7683", "#153e69", "#ffffff", "#1e5494", "#2d80ab",
            "#e7eef6", "#f7fafc", "#f7fafc", "#eef3f8", "#f5fbfe", "#eaf6fc", "#1e4c78", "#9a6b00",
            "#be2d91", "rgba(255,255,255,0.55)", "#0a1c30", "#ffffff");

    public static ThemeTokens Dark() =>
        new(
            "#0d1520", "#16202e", "rgba(92,189,229,0.14)", "rgba(92,189,229,0.08)", "rgba(92,189,229,0.28)",
            "#f0f2f5", "#c4c8cd", "#aab4bf", "#8b97a3", "#5cbde5", "#0d1520", "#7eccec", "#7eccec",
            "rgba(92,189,229,0.14)", "rgba(255,255,255,0.045)", "#131d2b", "#182435", "#122330", "#16293a",
            "#7eccec", "#f5b04a", "#e05bb5", "rgba(8,15,24,0.6)", "#0a1c30", "#ffffff");

    public static ThemeTokens Merge(ThemeTokens defaults, string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return defaults;
        }

        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidOperationException("Theme override must be a JSON object.");
        }

        return Merge(defaults, document.RootElement);
    }

    public static ThemeTokens Merge(ThemeTokens defaults, JsonElement overlay)
    {
        if (overlay.ValueKind != JsonValueKind.Object)
        {
            return defaults;
        }

        string Take(string name, string current) =>
            overlay.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString() ?? current
                : current;

        return new ThemeTokens(
            Take("bg", defaults.Bg),
            Take("card", defaults.Card),
            Take("line", defaults.Line),
            Take("lineSoft", defaults.LineSoft),
            Take("lineStrong", defaults.LineStrong),
            Take("ink", defaults.Ink),
            Take("body", defaults.Body),
            Take("ink2", defaults.Ink2),
            Take("muted", defaults.Muted),
            Take("accent", defaults.Accent),
            Take("accentInk", defaults.AccentInk),
            Take("accentHover", defaults.AccentHover),
            Take("link", defaults.Link),
            Take("tint", defaults.Tint),
            Take("hover", defaults.Hover),
            Take("stripeA", defaults.StripeA),
            Take("stripeB", defaults.StripeB),
            Take("stripeC", defaults.StripeC),
            Take("stripeD", defaults.StripeD),
            Take("chipReviewInk", defaults.ChipReviewInk),
            Take("amber", defaults.Amber),
            Take("magenta", defaults.Magenta),
            Take("overlay", defaults.Overlay),
            Take("chrome", defaults.Chrome),
            Take("chromeInk", defaults.ChromeInk));
    }

    public IReadOnlyDictionary<string, string> CssProperties() =>
        new Dictionary<string, string>
        {
            ["--kb-bg"] = Bg,
            ["--kb-card"] = Card,
            ["--kb-line"] = Line,
            ["--kb-line-soft"] = LineSoft,
            ["--kb-line-strong"] = LineStrong,
            ["--kb-ink"] = Ink,
            ["--kb-body"] = Body,
            ["--kb-ink2"] = Ink2,
            ["--kb-muted"] = Muted,
            ["--kb-accent"] = Accent,
            ["--kb-accent-ink"] = AccentInk,
            ["--kb-accent-hover"] = AccentHover,
            ["--kb-link"] = Link,
            ["--kb-tint"] = Tint,
            ["--kb-hover"] = Hover,
            ["--kb-stripe-a"] = StripeA,
            ["--kb-stripe-b"] = StripeB,
            ["--kb-stripe-c"] = StripeC,
            ["--kb-stripe-d"] = StripeD,
            ["--kb-chip-review-ink"] = ChipReviewInk,
            ["--kb-amber"] = Amber,
            ["--kb-magenta"] = Magenta,
            ["--kb-overlay"] = Overlay,
            ["--kb-chrome"] = Chrome,
            ["--kb-chrome-ink"] = ChromeInk,
        };
}

public sealed record TenantTheme(ThemeTokens Light, ThemeTokens Dark);

public sealed record TenantConfig(
    string AppTitle,
    string LogoText,
    string DocIdPrefix,
    string? SupportContact,
    TenantTheme Theme)
{
    public static TenantConfig Default() =>
        new("Knowledge Base", "Knowledge Base", "KB", null, new TenantTheme(ThemeTokens.Light(), ThemeTokens.Dark()));
}

public sealed record ErrorBody(string Error);

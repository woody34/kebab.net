using System.Text.Json;

namespace Kebab.Api;

/// <summary>
/// Palette a tenant may override. The shipped defaults are chosen so text
/// clears WCAG 1.4.3 (4.5:1) on the page background, on the tinted chip fill
/// derived from the same token, and for accent ink on an accent button. A
/// tenant that overrides them takes on that check itself.
/// </summary>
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
            "#e9edf4", "#ffffff", "rgba(11,26,46,0.08)", "rgba(11,26,46,0.05)", "rgba(11,26,46,0.14)",
            "#0b1a2e", "#3d4b60", "#3d4b60", "#606a7e", "#1a61a3", "#ffffff", "#14508a", "#1a61a3",
            "rgba(26,97,163,0.12)", "rgba(11,26,46,0.07)", "#f7fafc", "#eef3f8", "#f5fbfe", "#eaf6fc", "#1a61a3", "#7d5700",
            "#b12472", "rgba(233,237,244,0.55)", "#0b1a2e", "#ffffff");

    public static ThemeTokens Dark() =>
        new(
            "#060d19", "#121e32", "rgba(255,255,255,0.14)", "rgba(255,255,255,0.08)", "rgba(255,255,255,0.22)",
            "#f1f5fa", "#b6c1d2", "#b6c1d2", "#7d8ba1", "#3f97e0", "#06121f", "#5aa8ea", "#3f97e0",
            "rgba(63,151,224,0.18)", "rgba(255,255,255,0.08)", "#131d2b", "#182435", "#122330", "#16293a",
            "#3f97e0", "#f5b04a", "#e35aa6", "rgba(6,13,25,0.55)", "#060d19", "#ffffff");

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

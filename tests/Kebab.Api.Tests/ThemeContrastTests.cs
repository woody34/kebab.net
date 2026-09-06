using System.Globalization;

namespace Kebab.Api.Tests;

/// <summary>
/// The ADA is enforced against WCAG 2.1 AA, and 1.4.3 asks for 4.5:1 between
/// text and its background. The shipped palette is the default every tenant
/// starts from, so it has to clear that bar before anyone overrides it.
///
/// Three surfaces carry text in this UI: the page background, the tinted chip
/// fill (the same token at low alpha over the page background), and a solid
/// accent button. A token that reads fine on the page can still fail on its
/// own chip, which is exactly how the light palette regressed.
/// </summary>
public sealed class ThemeContrastTests
{
    private const double MinimumRatio = 4.5;

    public static TheoryData<string, string> TextTokens() => new()
    {
        { "light", "muted" },
        { "light", "body" },
        { "light", "ink" },
        { "light", "ink2" },
        { "light", "accent" },
        { "light", "link" },
        { "light", "amber" },
        { "light", "magenta" },
        { "dark", "muted" },
        { "dark", "body" },
        { "dark", "ink" },
        { "dark", "ink2" },
        { "dark", "accent" },
        { "dark", "link" },
        { "dark", "amber" },
        { "dark", "magenta" },
    };

    [Theory]
    [MemberData(nameof(TextTokens))]
    public void Default_text_colours_clear_4_5_to_1_on_the_page_background(string scheme, string token)
    {
        var theme = Theme(scheme);
        var ratio = Contrast(Token(theme, token), theme.Bg);
        Assert.True(
            ratio >= MinimumRatio,
            $"{scheme}.{token} ({Token(theme, token)}) on {theme.Bg} is {ratio:F2}:1, below {MinimumRatio}:1");
    }

    /// <summary>
    /// Chip fills, as the stylesheet mixes them: the token itself at a small
    /// alpha over the page background. Only these tokens get a chip.
    /// </summary>
    public static TheoryData<string, string, double> ChipTokens() => new()
    {
        { "light", "accent", 0.12 },
        { "light", "amber", 0.14 },
        { "light", "magenta", 0.10 },
        { "dark", "accent", 0.18 },
        { "dark", "amber", 0.16 },
        { "dark", "magenta", 0.14 },
    };

    [Theory]
    [MemberData(nameof(ChipTokens))]
    public void Default_chip_text_clears_4_5_to_1_on_its_own_tinted_fill(
        string scheme,
        string token,
        double alpha)
    {
        var theme = Theme(scheme);
        var colour = Token(theme, token);
        var chip = Composite(colour, alpha, theme.Bg);
        var ratio = Contrast(colour, chip);
        Assert.True(
            ratio >= MinimumRatio,
            $"{scheme}.{token} ({colour}) on its chip fill {chip} is {ratio:F2}:1, below {MinimumRatio}:1");
    }

    [Theory]
    [InlineData("light")]
    [InlineData("dark")]
    public void The_accent_tint_the_api_publishes_matches_the_accent_it_publishes(string scheme)
    {
        // `tint` is the accent chip fill; if it drifts from `accent` the chip
        // contrast measured above stops describing what ships.
        var theme = Theme(scheme);
        var expected = Composite(theme.Accent, TintAlpha(theme), theme.Bg);
        var actual = Composite(TintColour(theme), TintAlpha(theme), theme.Bg);
        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData("light")]
    [InlineData("dark")]
    public void Accent_button_ink_clears_4_5_to_1_on_the_accent_fill(string scheme)
    {
        var theme = Theme(scheme);
        foreach (var fill in new[] { theme.Accent, theme.AccentHover })
        {
            var ratio = Contrast(theme.AccentInk, fill);
            Assert.True(
                ratio >= MinimumRatio,
                $"{scheme} accentInk ({theme.AccentInk}) on {fill} is {ratio:F2}:1, below {MinimumRatio}:1");
        }
    }

    private static ThemeTokens Theme(string scheme) =>
        scheme == "dark" ? ThemeTokens.Dark() : ThemeTokens.Light();

    /// <summary>Colour inside the tint token, e.g. rgba(26,97,163,0.12).</summary>
    private static string TintColour(ThemeTokens theme)
    {
        var open = theme.Tint.IndexOf('(');
        var close = theme.Tint.IndexOf(')');
        var parts = theme.Tint[(open + 1)..close].Split(',');
        return $"#{int.Parse(parts[0].Trim(), CultureInfo.InvariantCulture):x2}"
            + $"{int.Parse(parts[1].Trim(), CultureInfo.InvariantCulture):x2}"
            + $"{int.Parse(parts[2].Trim(), CultureInfo.InvariantCulture):x2}";
    }

    private static string Token(ThemeTokens theme, string name) => name switch
    {
        "muted" => theme.Muted,
        "body" => theme.Body,
        "ink" => theme.Ink,
        "ink2" => theme.Ink2,
        "accent" => theme.Accent,
        "link" => theme.Link,
        "amber" => theme.Amber,
        "magenta" => theme.Magenta,
        _ => throw new ArgumentOutOfRangeException(nameof(name), name, "Unknown palette token"),
    };

    /// <summary>Alpha of the tint token, e.g. rgba(26,97,163,0.12) -> 0.12.</summary>
    private static double TintAlpha(ThemeTokens theme)
    {
        var open = theme.Tint.LastIndexOf(',');
        var close = theme.Tint.IndexOf(')');
        return double.Parse(
            theme.Tint[(open + 1)..close].Trim(),
            CultureInfo.InvariantCulture);
    }

    private static string Composite(string foreground, double alpha, string background)
    {
        var (fr, fg, fb) = Rgb(foreground);
        var (br, bg, bb) = Rgb(background);
        var r = (int)Math.Round((alpha * fr) + ((1 - alpha) * br));
        var g = (int)Math.Round((alpha * fg) + ((1 - alpha) * bg));
        var b = (int)Math.Round((alpha * fb) + ((1 - alpha) * bb));
        return $"#{r:x2}{g:x2}{b:x2}";
    }

    private static double Contrast(string a, string b)
    {
        var la = Luminance(a);
        var lb = Luminance(b);
        var (hi, lo) = la > lb ? (la, lb) : (lb, la);
        return (hi + 0.05) / (lo + 0.05);
    }

    private static double Luminance(string hex)
    {
        var (r, g, b) = Rgb(hex);
        return (0.2126 * Channel(r)) + (0.7152 * Channel(g)) + (0.0722 * Channel(b));
    }

    private static double Channel(int value)
    {
        var c = value / 255.0;
        return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }

    private static (int R, int G, int B) Rgb(string hex)
    {
        var text = hex.TrimStart('#');
        return (
            Convert.ToInt32(text[..2], 16),
            Convert.ToInt32(text[2..4], 16),
            Convert.ToInt32(text[4..6], 16));
    }
}

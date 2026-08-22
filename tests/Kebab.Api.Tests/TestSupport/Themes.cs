using Kebab.Api;

namespace Kebab.TestSupport;

public static class Themes
{
    /// <summary>Palette size derived from the ThemeTokens shape, not a magic count.</summary>
    public static int PaletteSize => typeof(ThemeTokens).GetProperties().Length;
}

namespace Kebab.Infrastructure.Assets;

/// <summary>
/// Path-safety rules shared by every asset store. A key is a '/'-separated list
/// of segments; each segment must be plain filename material so a key can never
/// name a parent directory, an absolute path, or a hidden traversal — even when
/// a segment (like a profile uid) originates from an external identity provider.
/// </summary>
public static class AssetKeys
{
    public static bool IsPathSafe(string key)
    {
        if (string.IsNullOrEmpty(key))
        {
            return false;
        }

        foreach (var segment in key.Split('/'))
        {
            if (segment.Length == 0 || segment.All(character => character == '.'))
            {
                return false;
            }

            if (!segment.All(character =>
                    char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '-'))
            {
                return false;
            }
        }

        return true;
    }
}

using System.Security.Cryptography;
using System.Text;
using Kebab.Domain;

namespace Kebab.Infrastructure.Auth;

public static class MachineTokens
{
    /// <summary>
    /// Constant-time equality over SHA-256 digests of both sides: no early exit
    /// on the first differing byte and no length leak, without padding games.
    /// </summary>
    public static bool Matches(string? configured, string presented)
    {
        if (string.IsNullOrEmpty(configured))
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(Encoding.UTF8.GetBytes(configured)),
            SHA256.HashData(Encoding.UTF8.GetBytes(presented)));
    }

    public static string? Presented(string? authorization)
    {
        if (string.IsNullOrWhiteSpace(authorization))
        {
            return null;
        }

        var value = authorization.Trim();
        return value.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? value["Bearer ".Length..].Trim()
            : value;
    }
}

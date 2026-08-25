using System.Text.Json;
using Kebab.Infrastructure.Bus;

namespace Kebab.Infrastructure.JwtAuth;

public static class JwtSidecar
{
    public static JwtAuthVerifier Create(Func<string, string?> env)
    {
        var secret = env("KEBAB_JWT_SECRET")
            ?? throw new InvalidOperationException("JWT sidecar requires KEBAB_JWT_SECRET.");
        var mapJson = env("KEBAB_JWT_ROLE_MAP") ?? "{}";
        var map = JsonSerializer.Deserialize<Dictionary<string, string>>(mapJson)
            ?? throw new InvalidOperationException("KEBAB_JWT_ROLE_MAP is malformed.");
        return new JwtAuthVerifier(
            secret,
            env("KEBAB_JWT_ROLES_CLAIM") ?? "roles",
            map);
    }
}

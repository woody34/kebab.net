using System.Text.Json;
using Kebab.Infrastructure.Bus;

namespace Kebab.Infrastructure.JwtAuth;

public sealed class JwtAuthPlugin : IAuthPlugin
{
    public string Id => "jwt";

    public AuthPluginBinding Create(PluginContext context)
    {
        var secret = context.Get("KEBAB_JWT_SECRET")
            ?? throw new InvalidOperationException("JWT auth is selected but KEBAB_JWT_SECRET is not set.");
        var mapJson = context.Get("KEBAB_JWT_ROLE_MAP") ?? "{}";
        var map = JsonSerializer.Deserialize<Dictionary<string, string>>(mapJson)
            ?? throw new InvalidOperationException("KEBAB_JWT_ROLE_MAP is malformed.");
        var verifier = new JwtAuthVerifier(
            secret,
            context.Get("KEBAB_JWT_ROLES_CLAIM") ?? "roles",
            map);
        return new AuthPluginBinding { Verifier = verifier, Login = verifier };
    }
}

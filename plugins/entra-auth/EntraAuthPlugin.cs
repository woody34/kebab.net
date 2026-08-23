using System.Text.Json;
using Kebab.Infrastructure.Bus;

namespace Kebab.Infrastructure.EntraAuth;

/// <summary>
/// Auth plugin that verifies Microsoft Entra (Azure AD) v2.0 JWTs and signs
/// in through the resource-owner password grant. Cookie issuance stays on the
/// host. Point KEBAB_ENTRA_AUTHORITY at a real tenant or the compose emulator.
/// </summary>
public sealed class EntraAuthPlugin : IAuthPlugin
{
    public string Id => "entra";

    public AuthPluginBinding Create(PluginContext context)
    {
        var authority = context.Get("KEBAB_ENTRA_AUTHORITY")
            ?? throw new InvalidOperationException(
                "Auth plugin 'entra' requires KEBAB_ENTRA_AUTHORITY.");
        var clientId = context.Get("KEBAB_ENTRA_CLIENT_ID")
            ?? throw new InvalidOperationException(
                "Auth plugin 'entra' requires KEBAB_ENTRA_CLIENT_ID.");
        var mapJson = context.Get("KEBAB_ENTRA_ROLE_MAP") ?? "{}";
        var map = JsonSerializer.Deserialize<Dictionary<string, string>>(mapJson)
            ?? throw new InvalidOperationException("KEBAB_ENTRA_ROLE_MAP is malformed.");
        var client = new EntraAuthClient(
            authority,
            clientId,
            context.Get("KEBAB_ENTRA_CLIENT_SECRET"),
            context.Get("KEBAB_ENTRA_AUDIENCE"),
            context.Get("KEBAB_ENTRA_TENANT_ID"),
            context.Get("KEBAB_ENTRA_METADATA"),
            context.Get("KEBAB_ENTRA_SCOPE") ?? "openid profile email",
            context.Get("KEBAB_ENTRA_ROLES_CLAIM") ?? "roles",
            map,
            context.Get("KEBAB_ENTRA_DEMO"),
            AllowHttp(context, authority),
            Truthy(context.Get("KEBAB_ENTRA_INSECURE_TLS")));
        return new AuthPluginBinding { Verifier = client, Login = client };
    }

    private static bool AllowHttp(PluginContext context, string authority)
    {
        var configured = context.Get("KEBAB_ENTRA_ALLOW_HTTP");
        if (configured is not null)
        {
            return Truthy(configured);
        }

        return authority.StartsWith("http://", StringComparison.OrdinalIgnoreCase);
    }

    private static bool Truthy(string? value) =>
        value is not null && value.Trim() is "1" or "true" or "TRUE" or "yes" or "YES";
}

using Kebab.Infrastructure.Bus;

namespace Kebab.Infrastructure.EntraAuth;

public static class EntraSidecar
{
    public static EntraAuthClient Create(Func<string, string?> env)
    {
        var authority = env("KEBAB_ENTRA_AUTHORITY")
            ?? throw new InvalidOperationException("Entra sidecar requires KEBAB_ENTRA_AUTHORITY.");
        var clientId = env("KEBAB_ENTRA_CLIENT_ID")
            ?? throw new InvalidOperationException("Entra sidecar requires KEBAB_ENTRA_CLIENT_ID.");
        return new EntraAuthClient(
            authority,
            clientId,
            env("KEBAB_ENTRA_CLIENT_SECRET"),
            env("KEBAB_ENTRA_AUDIENCE"),
            env("KEBAB_ENTRA_TENANT_ID"),
            env("KEBAB_ENTRA_METADATA"),
            env("KEBAB_ENTRA_SCOPE") ?? "openid profile email",
            env("KEBAB_ENTRA_ROLES_CLAIM") ?? "roles",
            NatsSidecar.RoleMap(env("KEBAB_ENTRA_ROLE_MAP")),
            env("KEBAB_ENTRA_DEMO"),
            AllowHttp(env, authority),
            NatsSidecar.Truthy(env("KEBAB_ENTRA_INSECURE_TLS")));
    }

    private static bool AllowHttp(Func<string, string?> env, string authority)
    {
        var configured = env("KEBAB_ENTRA_ALLOW_HTTP");
        if (configured is not null)
        {
            return NatsSidecar.Truthy(configured);
        }

        return authority.StartsWith("http://", StringComparison.OrdinalIgnoreCase);
    }
}

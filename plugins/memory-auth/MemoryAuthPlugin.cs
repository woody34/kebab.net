using Kebab.Infrastructure.Bus;

namespace Kebab.Infrastructure.MemoryAuth;

/// <summary>In-process auth plugin. The default when no auth plugin spec is set.</summary>
public sealed class MemoryAuthPlugin : IAuthPlugin
{
    public string Id => "memory";

    public AuthPluginBinding Create(PluginContext context)
    {
        var tokens = context.Get("KEBAB_DEV_TOKENS") ?? MemoryAuthAccounts.TokenMap;
        var verifier = new MemoryAuthVerifier(tokens);
        return new AuthPluginBinding { Verifier = verifier, Login = verifier };
    }
}

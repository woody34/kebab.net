namespace Kebab.Infrastructure.Bus;

/// <summary>
/// Leftover <c>KEBAB_*_PLUGIN</c> / repository-id keys fail closed. Persistence
/// and auth are chosen by <c>KEBAB_BUS</c>, not by loading a plugin.
/// </summary>
public static class LeftoverPlugins
{
    public static void Refuse(string? spec, string key)
    {
        if (string.IsNullOrEmpty(spec))
        {
            return;
        }

        throw new InvalidOperationException(
            $"In-process plugins were removed. Unset {key}={spec}. "
            + "The API only produces on the bus. Use KEBAB_BUS=nats with sidecars, "
            + "or KEBAB_BUS=loopback for in-memory consumers.");
    }
}

namespace Kebab.Infrastructure.Bus;

/// <summary>
/// Recognizes leftover in-process plugin ids so a stale <c>.env</c> fails
/// closed instead of silently talking to a sidecar that is not there.
/// </summary>
public static class PluginSpecs
{
    public static bool IsSidecar(string? spec) =>
        Equals(spec, "sidecar") || Equals(spec, "nats") || Equals(spec, "remote");

    public static bool IsMemory(string? spec) =>
        Equals(spec, "memory") || Equals(spec, "static");

    public static void RefuseInProcess(string? spec, string kind, bool loopback)
    {
        if (string.IsNullOrEmpty(spec) || IsSidecar(spec) || (loopback && IsMemory(spec)))
        {
            return;
        }

        throw new InvalidOperationException(
            $"In-process {kind} plugins were removed. The API only produces on the bus. "
            + $"Use KEBAB_BUS=nats with a {kind} sidecar, or KEBAB_BUS=loopback for the in-memory consumer. "
            + $"KEBAB_*_PLUGIN={spec} is not supported.");
    }

    private static bool Equals(string? spec, string expected) =>
        spec is not null && spec.Equals(expected, StringComparison.OrdinalIgnoreCase);
}

using Kebab.Domain;
using Microsoft.Extensions.Hosting;

namespace Kebab.Infrastructure.Bus;

/// <summary>
/// Settings view handed to a plugin. Plugins read their own keys; the host
/// never interprets vendor-specific configuration.
/// </summary>
public sealed class PluginContext(Func<string, string?> read)
{
    public string? Get(string key)
    {
        var value = read(key);
        return string.IsNullOrEmpty(value) ? null : value;
    }
}

/// <summary>
/// A process-local data plugin. Third parties implement this in their own
/// assembly; the API loads it by id or path and never names the vendor type.
/// </summary>
public interface IDataPlugin
{
    string Id { get; }

    DataPluginBinding Create(PluginContext context);
}

public sealed class DataPluginBinding
{
    public required DataStores Stores { get; init; }

    public IHostedService? Startup { get; init; }
}

/// <summary>
/// A process-local object-store plugin. Asset bytes stay off <c>kebab.data.*</c>.
/// </summary>
public interface IObjectPlugin
{
    string Id { get; }

    IObjectStore Create(PluginContext context);
}

/// <summary>
/// A process-local auth plugin. The host loads it by id or path and never
/// names the vendor type. Cookie issuance stays on the host.
/// </summary>
public interface IAuthPlugin
{
    string Id { get; }

    AuthPluginBinding Create(PluginContext context);
}

public sealed class AuthPluginBinding
{
    public required IAuthVerifier Verifier { get; init; }

    public ICredentialLogin? Login { get; init; }
}


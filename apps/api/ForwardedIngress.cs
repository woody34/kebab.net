using System.Net;
using Microsoft.AspNetCore.HttpOverrides;

namespace Kebab.Api;

/// <summary>
/// What the app is allowed to believe about the hop in front of it.
///
/// TLS terminates at the ingress and the container is spoken to over plain
/// HTTP, so <c>Request.IsHttps</c> is false for every request a reader made
/// over HTTPS. Left uncorrected that decides two things wrongly: the session
/// cookie loses <c>Secure</c>, and HSTS is never sent.
///
/// The correction cannot simply be to trust <c>X-Forwarded-Proto</c>, because
/// any caller can send one. Two separate rules apply instead:
///
/// <list type="bullet">
/// <item>Transport security fails closed. Outside development the cookie is
/// <c>Secure</c> and HSTS is sent whatever the headers say, so a proxy that is
/// misconfigured, or absent, cannot quietly downgrade a session.</item>
/// <item>Forwarded headers are read only where an operator has said a proxy
/// sits, through <c>KEBAB_TRUSTED_PROXIES</c>. That is what makes the client
/// address worth attributing a failed login to.</item>
/// </list>
/// </summary>
public sealed class ForwardedIngress
{
    /// <summary>
    /// Trusted sources for <c>X-Forwarded-*</c>: a comma-separated list of
    /// addresses or CIDR ranges, or the word <c>ingress</c> where the platform
    /// is the only way in and its address is not stable. Cloud Run is the
    /// second case: nothing reaches the container except its front end, which
    /// overwrites the forwarded headers on the way through.
    /// </summary>
    public const string TrustedProxiesKey = "KEBAB_TRUSTED_PROXIES";

    private const string PlatformIngress = "ingress";

    private ForwardedIngress(bool requireSecureTransport, ForwardedHeadersOptions? forwarding)
    {
        RequireSecureTransport = requireSecureTransport;
        Forwarding = forwarding;
    }

    /// <summary>
    /// The cookie must carry <c>Secure</c> and the response must carry HSTS,
    /// regardless of the scheme this hop arrived on.
    /// </summary>
    public bool RequireSecureTransport { get; }

    /// <summary>Null when no proxy is trusted, so no forwarded header is read.</summary>
    public ForwardedHeadersOptions? Forwarding { get; }

    public static ForwardedIngress Resolve(IConfiguration configuration, bool isDevelopment)
    {
        var declared = (configuration[TrustedProxiesKey] ?? string.Empty).Trim();
        if (declared.Length == 0)
        {
            return new ForwardedIngress(!isDevelopment, forwarding: null);
        }

        var options = new ForwardedHeadersOptions
        {
            ForwardedHeaders = ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedFor,
            // One hop. A longer chain is a chain of callers we have not vetted,
            // and the nearest entry is the only one the trusted proxy wrote.
            ForwardLimit = 1,
        };

        // Both default to loopback, which would silently trust a sidecar.
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();

        if (string.Equals(declared, PlatformIngress, StringComparison.OrdinalIgnoreCase))
        {
            // The operator asserts the container is unreachable except through
            // the platform's front end, so there is no address to pin to.
            return new ForwardedIngress(requireSecureTransport: !isDevelopment, options);
        }

        foreach (var entry in declared.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (TryNetwork(entry, out var network) && network is { } range)
            {
                options.KnownIPNetworks.Add(range);
            }
            else if (IPAddress.TryParse(entry, out var address))
            {
                options.KnownProxies.Add(address);
            }
        }

        // Every entry was unparseable: trust nothing rather than everything.
        if (options.KnownIPNetworks.Count == 0 && options.KnownProxies.Count == 0)
        {
            return new ForwardedIngress(!isDevelopment, forwarding: null);
        }

        return new ForwardedIngress(!isDevelopment, options);
    }

    private static bool TryNetwork(string entry, out System.Net.IPNetwork? network)
    {
        network = null;
        var slash = entry.IndexOf('/', StringComparison.Ordinal);
        if (slash < 0
            || !IPAddress.TryParse(entry[..slash], out var prefix)
            || !int.TryParse(entry[(slash + 1)..], out var length))
        {
            return false;
        }

        var bits = prefix.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6 ? 128 : 32;
        if (length < 0 || length > bits)
        {
            return false;
        }

        network = new System.Net.IPNetwork(prefix, length);
        return true;
    }
}

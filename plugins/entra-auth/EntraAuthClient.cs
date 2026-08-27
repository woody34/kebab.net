using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Json;
using Kebab.Domain;
using Kebab.Infrastructure.Auth;
using Microsoft.IdentityModel.Tokens;

namespace Kebab.Infrastructure.EntraAuth;

public sealed class EntraAuthClient : IAuthVerifier, ICredentialLogin, IDisposable
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    private readonly string _authority;
    private readonly string _clientId;
    private readonly string? _clientSecret;
    private readonly string? _audience;
    private readonly string? _tenantId;
    private readonly string _metadataAddress;
    private readonly string _scope;
    private readonly string _rolesClaim;
    private readonly Dictionary<string, Role> _roleMap;
    private readonly IReadOnlyList<DemoLogin> _demo;
    private readonly HttpClient _http;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private string? _issuer;
    private string? _tokenEndpoint;
    private IReadOnlyCollection<SecurityKey>? _keys;

    public EntraAuthClient(
        string authority,
        string clientId,
        string? clientSecret,
        string? audience,
        string? tenantId,
        string? metadataAddress,
        string scope,
        string rolesClaim,
        IReadOnlyDictionary<string, string> roleMap,
        string? demoJson,
        bool allowHttp,
        bool insecureTls,
        HttpMessageHandler? handler = null)
    {
        if (string.IsNullOrWhiteSpace(authority))
        {
            throw new InvalidOperationException("Entra auth is selected but KEBAB_ENTRA_AUTHORITY is not set.");
        }

        if (string.IsNullOrWhiteSpace(clientId))
        {
            throw new InvalidOperationException("Entra auth is selected but KEBAB_ENTRA_CLIENT_ID is not set.");
        }

        _authority = authority.Trim().TrimEnd('/');
        _clientId = clientId.Trim();
        _clientSecret = string.IsNullOrWhiteSpace(clientSecret) ? null : clientSecret;
        _audience = string.IsNullOrWhiteSpace(audience) ? null : audience.Trim();
        _tenantId = string.IsNullOrWhiteSpace(tenantId) ? null : tenantId.Trim();
        _metadataAddress = string.IsNullOrWhiteSpace(metadataAddress)
            ? _authority + "/.well-known/openid-configuration"
            : metadataAddress.Trim();
        _scope = string.IsNullOrWhiteSpace(scope) ? "openid profile email" : scope.Trim();
        _rolesClaim = string.IsNullOrWhiteSpace(rolesClaim) ? "roles" : rolesClaim.Trim();
        _roleMap = roleMap.ToDictionary(
            entry => entry.Key,
            entry => Roles.Named(entry.Value) ?? throw new InvalidOperationException(
                $"Entra role map names unknown domain role \"{entry.Value}\""));
        _demo = ParseDemo(demoJson);
        _http = handler is null
            ? new HttpClient(CreateHandler(allowHttp, insecureTls), disposeHandler: true)
            : new HttpClient(handler, disposeHandler: false);
        _http.Timeout = TimeSpan.FromSeconds(15);
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
    }

    public void Dispose()
    {
        _http.Dispose();
        _gate.Dispose();
        GC.SuppressFinalize(this);
    }

    public async Task<Result<Session, AuthError>> Verify(string bearer)
    {
        var presented = MachineTokens.Presented(bearer);
        if (string.IsNullOrEmpty(presented))
        {
            return Result<Session, AuthError>.Err(new AuthError.MissingToken());
        }

        return await SessionFromJwt(presented);
    }

    public async Task<Result<Session, AuthError>> SignIn(string identifier, string password)
    {
        if (string.IsNullOrWhiteSpace(identifier) || string.IsNullOrWhiteSpace(password))
        {
            return Result<Session, AuthError>.Err(new AuthError.InvalidToken("Invalid email or password"));
        }

        try
        {
            await EnsureMetadata();
            if (string.IsNullOrEmpty(_tokenEndpoint))
            {
                return Result<Session, AuthError>.Err(
                    new AuthError.Unavailable("Entra discovery did not advertise a token endpoint"));
            }

            var fields = new Dictionary<string, string>
            {
                ["client_id"] = _clientId,
                ["grant_type"] = "password",
                ["username"] = identifier.Trim(),
                ["password"] = password,
                ["scope"] = _scope,
            };
            if (_clientSecret is not null)
            {
                fields["client_secret"] = _clientSecret;
            }

            using var response = await _http.PostAsync(
                _tokenEndpoint,
                new FormUrlEncodedContent(fields));
            var body = await response.Content.ReadAsStringAsync();
            if (!response.IsSuccessStatusCode)
            {
                if ((int)response.StatusCode >= 500)
                {
                    return Result<Session, AuthError>.Err(
                        new AuthError.Unavailable($"Entra token endpoint failed ({(int)response.StatusCode})"));
                }

                return Result<Session, AuthError>.Err(new AuthError.InvalidToken("Invalid email or password"));
            }

            using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(body) ? "{}" : body);
            var token = Str(document.RootElement, "id_token") ?? Str(document.RootElement, "access_token");
            if (string.IsNullOrEmpty(token))
            {
                return Result<Session, AuthError>.Err(new AuthError.InvalidToken("Entra did not return an id or access token"));
            }

            return await SessionFromJwt(token);
        }
        catch (Exception error) when (IsTransport(error))
        {
            return Result<Session, AuthError>.Err(new AuthError.Unavailable(error.Message));
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            return Result<Session, AuthError>.Err(new AuthError.InvalidToken(error.Message));
        }
    }

    public IReadOnlyList<DemoLogin> DemoLogins() => _demo;

    private async Task<Result<Session, AuthError>> SessionFromJwt(string jwt)
    {
        try
        {
            await EnsureMetadata();
            var parameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = _issuer,
                ValidateAudience = true,
                ValidAudiences = Audiences(),
                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,
                IssuerSigningKeys = _keys,
                ClockSkew = TimeSpan.FromMinutes(1),
                NameClaimType = "name",
                RoleClaimType = _rolesClaim,
            };
            var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
            var principal = handler.ValidateToken(jwt, parameters, out _);
            var uid = Claim(principal, "oid") ?? Claim(principal, "sub");
            if (string.IsNullOrEmpty(uid))
            {
                return Result<Session, AuthError>.Err(new AuthError.InvalidToken("Token has no subject"));
            }

            if (_tenantId is not null)
            {
                var tid = Claim(principal, "tid");
                if (!string.IsNullOrEmpty(tid) &&
                    !string.Equals(tid, _tenantId, StringComparison.OrdinalIgnoreCase))
                {
                    return Result<Session, AuthError>.Err(new AuthError.InvalidToken("Token tenant does not match KEBAB_ENTRA_TENANT_ID"));
                }
            }

            var email = Claim(principal, "preferred_username")
                ?? Claim(principal, "upn")
                ?? Claim(principal, "email");
            var name = Claim(principal, "name") ?? email;
            var roles = ReadRoles(principal);
            if (roles.Count == 0)
            {
                foreach (var identifier in new[] { email, Claim(principal, "preferred_username"), Claim(principal, "upn") })
                {
                    if (identifier is not null && MapRole(identifier) is Role role)
                    {
                        roles.Add(role);
                    }
                }
            }

            return Result<Session, AuthError>.Ok(new Session(uid, name, roles.Distinct().ToList(), email));
        }
        catch (Exception error) when (IsTransport(error))
        {
            return Result<Session, AuthError>.Err(new AuthError.Unavailable(error.Message));
        }
        catch (Exception error)
        {
            return Result<Session, AuthError>.Err(new AuthError.InvalidToken(error.Message));
        }
    }

    private List<Role> ReadRoles(ClaimsPrincipal principal)
    {
        var values = new List<string>();
        foreach (var claim in principal.FindAll(_rolesClaim))
        {
            values.AddRange(SplitClaim(claim.Value));
        }

        return values.Select(MapRole).OfType<Role>().Distinct().ToList();
    }

    private static string[] SplitClaim(string value)
    {
        var trimmed = value.Trim();
        if (trimmed.StartsWith('[') && trimmed.EndsWith(']'))
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<string[]>(trimmed);
                if (parsed is not null)
                {
                    return parsed;
                }
            }
            catch (JsonException)
            {
            }
        }

        return trimmed.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    private Role? MapRole(string providerName)
    {
        if (_roleMap.Count > 0)
        {
            return _roleMap.TryGetValue(providerName, out var mapped) ? mapped : null;
        }

        return Roles.Named(providerName);
    }

    private IEnumerable<string> Audiences()
    {
        yield return _clientId;
        if (_audience is not null && !string.Equals(_audience, _clientId, StringComparison.Ordinal))
        {
            yield return _audience;
        }
    }

    private async Task EnsureMetadata()
    {
        if (_keys is not null && _tokenEndpoint is not null && _issuer is not null)
        {
            return;
        }

        await _gate.WaitAsync();
        try
        {
            if (_keys is not null && _tokenEndpoint is not null && _issuer is not null)
            {
                return;
            }

            using var discovery = await _http.GetAsync(_metadataAddress);
            var discoveryBody = await discovery.Content.ReadAsStringAsync();
            if (!discovery.IsSuccessStatusCode)
            {
                throw new InvalidOperationException(
                    $"Entra discovery failed ({(int)discovery.StatusCode}) at {_metadataAddress}.");
            }

            using var document = JsonDocument.Parse(discoveryBody);
            _issuer = Str(document.RootElement, "issuer") ?? _authority;
            _tokenEndpoint = RewriteAdvertisedUrl(Str(document.RootElement, "token_endpoint"), _metadataAddress);
            var jwksUri = RewriteAdvertisedUrl(Str(document.RootElement, "jwks_uri"), _metadataAddress);
            if (string.IsNullOrEmpty(jwksUri))
            {
                throw new InvalidOperationException("Entra discovery document has no jwks_uri.");
            }

            using var jwksResponse = await _http.GetAsync(jwksUri);
            var jwksBody = await jwksResponse.Content.ReadAsStringAsync();
            if (!jwksResponse.IsSuccessStatusCode)
            {
                throw new InvalidOperationException(
                    $"Entra JWKS fetch failed ({(int)jwksResponse.StatusCode}).");
            }

            _keys = new JsonWebKeySet(jwksBody).GetSigningKeys().ToList();
        }
        finally
        {
            _gate.Release();
        }
    }

    private static HttpClientHandler CreateHandler(bool allowHttp, bool insecureTls)
    {
        var handler = new HttpClientHandler();
        if (insecureTls)
        {
            handler.ServerCertificateCustomValidationCallback = (_, _, _, _) => true;
        }

        _ = allowHttp;
        return handler;
    }

    private static List<DemoLogin> ParseDemo(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        return JsonSerializer.Deserialize<List<DemoLogin>>(json, Json) ?? [];
    }

    private static string? Claim(ClaimsPrincipal principal, string type) =>
        principal.FindFirst(type)?.Value;

    private static string? Str(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    /// <summary>
    /// Compose sets PUBLIC_ORIGIN to the host loopback so a browser can open
    /// :8443. Discovery then advertises token and JWKS URLs on 127.0.0.1,
    /// which inside the sidecar container is the sidecar itself. Keep the
    /// advertised issuer for JWT validation; fetch token/JWKS on the host we
    /// already reached.
    /// </summary>
    public static string? RewriteAdvertisedUrl(string? advertised, string reached)
    {
        if (string.IsNullOrWhiteSpace(advertised)
            || !Uri.TryCreate(advertised, UriKind.Absolute, out var advertisedUri)
            || !Uri.TryCreate(reached, UriKind.Absolute, out var reachedUri)
            || !IsLoopback(advertisedUri.Host))
        {
            return advertised;
        }

        var builder = new UriBuilder(advertisedUri)
        {
            Scheme = reachedUri.Scheme,
            Host = reachedUri.Host,
            Port = reachedUri.IsDefaultPort ? -1 : reachedUri.Port,
        };
        return builder.Uri.ToString();
    }

    private static bool IsLoopback(string host) =>
        IPAddress.TryParse(host, out var address) && IPAddress.IsLoopback(address)
        || host.Equals("localhost", StringComparison.OrdinalIgnoreCase);

    private static bool IsTransport(Exception error) =>
        error is HttpRequestException or TaskCanceledException or InvalidOperationException;
}

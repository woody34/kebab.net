using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Kebab.Domain;
using Kebab.Infrastructure.EntraAuth;
using Microsoft.IdentityModel.Tokens;

namespace Kebab.Api.Tests;

public sealed class EntraAuthClientTests
{
    private const string Authority = "http://entra.test/tenant/v2.0";
    private const string ClientId = "kebab-spa";
    private const string Issuer = "http://entra.test/tenant/v2.0";

    [Fact]
    public async Task A_valid_token_yields_the_session_from_oid_name_and_roles()
    {
        using var keys = RsaKeys.Create();
        var client = Client(keys);
        var token = keys.Mint(sub: "pairwise", oid: "user-42", name: "Rae", email: "rae@kebab.local", roles: ["Reviewer"]);

        var verified = await client.Verify($"Bearer {token}");
        Assert.True(verified.IsOk, verified.Error?.Message);
        Assert.Equal("user-42", verified.Value!.Uid);
        Assert.Equal("Rae", verified.Value.Name);
        Assert.Equal("rae@kebab.local", verified.Value.Email);
        Assert.Equal([Role.Reviewer], verified.Value.Roles);
    }

    [Fact]
    public async Task A_token_signed_with_the_wrong_key_is_refused()
    {
        using var keys = RsaKeys.Create();
        using var other = RsaKeys.Create();
        var client = Client(keys);
        var token = other.Mint(sub: "u42", oid: "u42", name: "Rae", email: "rae@kebab.local", roles: ["Reviewer"]);

        var verified = await client.Verify($"Bearer {token}");
        Assert.False(verified.IsOk);
        Assert.IsType<AuthError.InvalidToken>(verified.Error);
    }

    [Fact]
    public async Task An_expired_token_is_refused()
    {
        using var keys = RsaKeys.Create();
        var client = Client(keys);
        var token = keys.Mint(
            sub: "u42",
            oid: "u42",
            name: "Rae",
            email: "rae@kebab.local",
            roles: ["Reviewer"],
            expires: DateTime.UtcNow.AddHours(-2));

        var verified = await client.Verify($"Bearer {token}");
        Assert.False(verified.IsOk);
        Assert.IsType<AuthError.InvalidToken>(verified.Error);
    }

    [Fact]
    public async Task A_token_without_oid_or_sub_is_refused()
    {
        using var keys = RsaKeys.Create();
        var client = Client(keys);
        var token = keys.Mint(sub: null, oid: null, name: "Rae", email: "rae@kebab.local", roles: ["Reviewer"]);

        var verified = await client.Verify($"Bearer {token}");
        Assert.False(verified.IsOk);
        Assert.Equal("Token has no subject", verified.Error!.Message);
    }

    [Fact]
    public async Task A_configured_role_map_translates_app_roles()
    {
        using var keys = RsaKeys.Create();
        var client = Client(keys, map: new Dictionary<string, string> { ["kb-admin"] = "Admin" });
        var token = keys.Mint(sub: "u42", oid: "u42", name: "Ada", email: "ada@kebab.local", roles: ["kb-admin"]);

        var verified = await client.Verify($"Bearer {token}");
        Assert.True(verified.IsOk, verified.Error?.Message);
        Assert.Equal([Role.Admin], verified.Value!.Roles);
    }

    [Fact]
    public async Task A_configured_role_map_is_exhaustive_and_drops_unmapped_values()
    {
        using var keys = RsaKeys.Create();
        var client = Client(keys, map: new Dictionary<string, string> { ["kb-admin"] = "Admin" });
        var token = keys.Mint(
            sub: "u42",
            oid: "u42",
            name: "Rae",
            email: "rae@kebab.local",
            roles: ["Reviewer", "mystery-role"]);

        var verified = await client.Verify($"Bearer {token}");
        Assert.True(verified.IsOk, verified.Error?.Message);
        Assert.Empty(verified.Value!.Roles);
    }

    [Fact]
    public async Task Without_a_role_map_domain_role_names_pass_through()
    {
        using var keys = RsaKeys.Create();
        var client = Client(keys);
        var token = keys.Mint(
            sub: "u42",
            oid: "u42",
            name: "Rae",
            email: "rae@kebab.local",
            roles: ["Reviewer", "mystery-role"]);

        var verified = await client.Verify($"Bearer {token}");
        Assert.True(verified.IsOk, verified.Error?.Message);
        Assert.Equal([Role.Reviewer], verified.Value!.Roles);
    }

    [Fact]
    public async Task When_the_token_has_no_roles_the_map_can_assign_one_from_email()
    {
        using var keys = RsaKeys.Create();
        var client = Client(keys, map: new Dictionary<string, string>
        {
            ["Reader"] = "Reader",
            ["rhea@kebab.local"] = "Reader",
        });
        var token = keys.Mint(sub: "u1", oid: "u1", name: "Rhea", email: "rhea@kebab.local", roles: []);

        var verified = await client.Verify($"Bearer {token}");
        Assert.True(verified.IsOk, verified.Error?.Message);
        Assert.Equal([Role.Reader], verified.Value!.Roles);
    }

    [Fact]
    public async Task Sign_in_exchanges_password_for_an_id_token_and_yields_the_session()
    {
        using var keys = RsaKeys.Create();
        var client = Client(keys);
        var signedIn = await client.SignIn("rhea@kebab.local", "reader");
        Assert.True(signedIn.IsOk, signedIn.Error?.Message);
        Assert.Equal("u-reader", signedIn.Value!.Uid);
        Assert.Equal([Role.Reader], signedIn.Value.Roles);
    }

    [Fact]
    public async Task Sign_in_with_the_wrong_password_is_refused()
    {
        using var keys = RsaKeys.Create();
        var client = Client(keys);
        var signedIn = await client.SignIn("rhea@kebab.local", "nope");
        Assert.False(signedIn.IsOk);
        Assert.IsType<AuthError.InvalidToken>(signedIn.Error);
    }

    [Fact]
    public void Sidecar_requires_authority_and_client_id()
    {
        var missingAuthority = Assert.Throws<InvalidOperationException>(
            () => EntraSidecar.Create(_ => null));
        Assert.Contains("KEBAB_ENTRA_AUTHORITY", missingAuthority.Message, StringComparison.Ordinal);
        var missingClient = Assert.Throws<InvalidOperationException>(
            () => EntraSidecar.Create(key => key == "KEBAB_ENTRA_AUTHORITY" ? Authority : null));
        Assert.Contains("KEBAB_ENTRA_CLIENT_ID", missingClient.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Loopback_discovery_urls_are_fetched_on_the_authority_host()
    {
        var rewritten = EntraAuthClient.RewriteAdvertisedUrl(
            "http://127.0.0.1:8443/oauth2/v2.0/token",
            "http://entra:8443/6f89cf12-978b-4d23-ac18-9ef0c127cf87/v2.0/.well-known/openid-configuration");
        Assert.Equal("http://entra:8443/oauth2/v2.0/token", rewritten);
        Assert.Equal(
            "http://login.microsoftonline.com/tenant/discovery/v2.0/keys",
            EntraAuthClient.RewriteAdvertisedUrl(
                "http://login.microsoftonline.com/tenant/discovery/v2.0/keys",
                "https://login.microsoftonline.com/tenant/v2.0/.well-known/openid-configuration"));
    }

    [Fact]
    public async Task Sign_in_follows_loopback_discovery_urls_on_the_authority_host()
    {
        using var keys = RsaKeys.Create();
        var advertised = "http://127.0.0.1:8443";
        var client = Client(keys, advertisedOrigin: advertised);
        var signedIn = await client.SignIn("rhea@kebab.local", "reader");
        Assert.True(signedIn.IsOk, signedIn.Error?.Message);
        Assert.Equal("u-reader", signedIn.Value!.Uid);
        Assert.Equal([Role.Reader], signedIn.Value.Roles);
    }

    [Fact]
    public async Task Sign_in_when_entra_refuses_the_connection_is_unavailable()
    {
        using var keys = RsaKeys.Create();
        var client = Client(keys, unreachable: true);
        var signedIn = await client.SignIn("ada@kebab.local", "admin");
        Assert.False(signedIn.IsOk);
        Assert.IsType<AuthError.Unavailable>(signedIn.Error);
        Assert.Contains("127.0.0.1:8443", signedIn.Error!.Message, StringComparison.Ordinal);
    }

    private static EntraAuthClient Client(
        RsaKeys keys,
        IReadOnlyDictionary<string, string>? map = null,
        string? advertisedOrigin = null,
        bool unreachable = false) =>
        new(
            Authority,
            ClientId,
            clientSecret: null,
            audience: null,
            tenantId: "tenant",
            metadataAddress: null,
            scope: "openid profile email",
            rolesClaim: "roles",
            roleMap: map ?? new Dictionary<string, string>(),
            demoJson: null,
            allowHttp: true,
            insecureTls: false,
            handler: keys.Handler(advertisedOrigin, unreachable));

    private sealed class RsaKeys : IDisposable
    {
        private readonly RSA _rsa = RSA.Create(2048);
        private readonly RsaSecurityKey _key;

        private RsaKeys()
        {
            _key = new RsaSecurityKey(_rsa) { KeyId = "test-key" };
        }

        public static RsaKeys Create() => new();

        public HttpMessageHandler Handler(string? advertisedOrigin = null, bool unreachable = false) =>
            new StubHandler(this, advertisedOrigin, unreachable);

        public string Mint(
            string? sub,
            string? oid,
            string name,
            string email,
            IReadOnlyList<string> roles,
            DateTime? expires = null,
            string? issuer = null)
        {
            var claims = new List<Claim>
            {
                new("name", name),
                new("preferred_username", email),
                new("email", email),
                new("tid", "tenant"),
            };
            if (sub is not null)
            {
                claims.Add(new Claim("sub", sub));
            }

            if (oid is not null)
            {
                claims.Add(new Claim("oid", oid));
            }

            claims.AddRange(roles.Select(role => new Claim("roles", role)));
            var token = new JwtSecurityToken(
                issuer: issuer ?? Issuer,
                audience: ClientId,
                claims: claims,
                notBefore: (expires ?? DateTime.UtcNow).AddHours(-1),
                expires: expires ?? DateTime.UtcNow.AddHours(1),
                signingCredentials: new SigningCredentials(_key, SecurityAlgorithms.RsaSha256));
            return new JwtSecurityTokenHandler().WriteToken(token);
        }

        public string Jwks()
        {
            var parameters = _rsa.ExportParameters(includePrivateParameters: false);
            return JsonSerializer.Serialize(new
            {
                keys = new[]
                {
                    new
                    {
                        kty = "RSA",
                        use = "sig",
                        alg = "RS256",
                        kid = "test-key",
                        n = Base64UrlEncoder.Encode(parameters.Modulus),
                        e = Base64UrlEncoder.Encode(parameters.Exponent),
                    },
                },
            });
        }

        public void Dispose() => _rsa.Dispose();

        private sealed class StubHandler(RsaKeys keys, string? advertisedOrigin, bool unreachable) : HttpMessageHandler
        {
            protected override async Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                if (unreachable)
                {
                    throw new HttpRequestException("Connection refused (127.0.0.1:8443)");
                }

                var host = request.RequestUri?.Host ?? "";
                if (host is "127.0.0.1" or "localhost")
                {
                    throw new HttpRequestException($"Connection refused ({host}:{request.RequestUri?.Port})");
                }

                var advertised = advertisedOrigin ?? Authority;
                var issuer = advertisedOrigin is null ? Issuer : advertisedOrigin.TrimEnd('/') + "/tenant/v2.0";
                var path = request.RequestUri?.AbsolutePath ?? "";
                if (path.EndsWith("/.well-known/openid-configuration", StringComparison.Ordinal))
                {
                    var discovery = JsonSerializer.Serialize(new
                    {
                        issuer,
                        jwks_uri = advertised.TrimEnd('/') + "/discovery/v2.0/keys",
                        token_endpoint = advertised.TrimEnd('/') + "/oauth2/v2.0/token",
                    });
                    return Json(discovery);
                }

                if (path.EndsWith("/discovery/v2.0/keys", StringComparison.Ordinal))
                {
                    return Json(keys.Jwks());
                }

                if (path.EndsWith("/oauth2/v2.0/token", StringComparison.Ordinal)
                    && request.Method == HttpMethod.Post)
                {
                    var body = await request.Content!.ReadAsStringAsync(cancellationToken);
                    var form = body.Split('&')
                        .Select(part => part.Split('=', 2))
                        .Where(pair => pair.Length == 2)
                        .ToDictionary(
                            pair => Uri.UnescapeDataString(pair[0].Replace('+', ' ')),
                            pair => Uri.UnescapeDataString(pair[1].Replace('+', ' ')),
                            StringComparer.Ordinal);
                    if (form.GetValueOrDefault("username") == "rhea@kebab.local"
                        && form.GetValueOrDefault("password") == "reader")
                    {
                        var token = keys.Mint(
                            sub: "u-reader",
                            oid: "u-reader",
                            name: "Rhea",
                            email: "rhea@kebab.local",
                            roles: ["Reader"],
                            issuer: advertisedOrigin is null ? Issuer : advertisedOrigin.TrimEnd('/') + "/tenant/v2.0");
                        return Json(JsonSerializer.Serialize(new
                        {
                            token_type = "Bearer",
                            expires_in = 3600,
                            id_token = token,
                            access_token = token,
                        }));
                    }

                    return new HttpResponseMessage(HttpStatusCode.BadRequest)
                    {
                        Content = new StringContent("""{"error":"invalid_grant"}""", Encoding.UTF8, "application/json"),
                    };
                }

                return new HttpResponseMessage(HttpStatusCode.NotFound);
            }

            private static HttpResponseMessage Json(string payload) =>
                new(HttpStatusCode.OK)
                {
                    Content = new StringContent(payload, Encoding.UTF8, "application/json"),
                };
        }
    }
}

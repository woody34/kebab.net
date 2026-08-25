using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Kebab.Domain;
using Kebab.Infrastructure.Auth;
using Kebab.Infrastructure.JwtAuth;
using Microsoft.IdentityModel.Tokens;

namespace Kebab.Api.Tests;

public sealed class JwtAuthVerifierTests
{
    private const string Secret = "test-secret-test-secret-test-secret!";

    [Fact]
    public async Task A_valid_token_yields_the_session_from_sub_name_and_roles()
    {
        var verifier = new JwtAuthVerifier(Secret, "roles", new Dictionary<string, string>());
        var token = Mint(Secret, sub: "u42", name: "Rae", roles: ["Reviewer"]);

        var verified = await verifier.Verify($"Bearer {token}");
        Assert.True(verified.IsOk, verified.Error?.Message);
        Assert.Equal("u42", verified.Value!.Uid);
        Assert.Equal("Rae", verified.Value.Name);
        Assert.Equal([Role.Reviewer], verified.Value.Roles);
    }

    [Fact]
    public async Task A_token_signed_with_the_wrong_secret_is_refused_with_a_generic_error()
    {
        var verifier = new JwtAuthVerifier(Secret, "roles", new Dictionary<string, string>());
        var token = Mint("wrong-secret-wrong-secret-wrong-secret", sub: "u42", name: "Rae", roles: ["Reviewer"]);

        var verified = await verifier.Verify($"Bearer {token}");
        Assert.False(verified.IsOk);
        Assert.IsType<AuthError.InvalidToken>(verified.Error);
    }

    [Fact]
    public async Task An_expired_token_is_refused()
    {
        var verifier = new JwtAuthVerifier(Secret, "roles", new Dictionary<string, string>());
        var token = Mint(Secret, sub: "u42", name: "Rae", roles: ["Reviewer"], expires: DateTime.UtcNow.AddHours(-2));

        var verified = await verifier.Verify($"Bearer {token}");
        Assert.False(verified.IsOk);
        Assert.IsType<AuthError.InvalidToken>(verified.Error);
    }

    [Fact]
    public async Task A_token_without_a_subject_is_refused()
    {
        var verifier = new JwtAuthVerifier(Secret, "roles", new Dictionary<string, string>());
        var token = Mint(Secret, sub: null, name: "Rae", roles: ["Reviewer"]);

        var verified = await verifier.Verify($"Bearer {token}");
        Assert.False(verified.IsOk);
        Assert.Equal("Token has no subject", verified.Error!.Message);
    }

    [Fact]
    public async Task A_configured_role_map_translates_provider_roles()
    {
        var verifier = new JwtAuthVerifier(Secret, "roles", new Dictionary<string, string> { ["kb-admin"] = "Admin" });
        var token = Mint(Secret, sub: "u42", name: "Ada", roles: ["kb-admin"]);

        var verified = await verifier.Verify($"Bearer {token}");
        Assert.True(verified.IsOk, verified.Error?.Message);
        Assert.Equal([Role.Admin], verified.Value!.Roles);
    }

    [Fact]
    public async Task A_configured_role_map_is_exhaustive_and_drops_unmapped_values()
    {
        var verifier = new JwtAuthVerifier(Secret, "roles", new Dictionary<string, string> { ["kb-admin"] = "Admin" });
        // "Reviewer" matches a domain role by name, but with a map configured
        // the map is the whole vocabulary — the value must be dropped.
        var token = Mint(Secret, sub: "u42", name: "Rae", roles: ["Reviewer", "mystery-role"]);

        var verified = await verifier.Verify($"Bearer {token}");
        Assert.True(verified.IsOk, verified.Error?.Message);
        Assert.Empty(verified.Value!.Roles);
    }

    [Fact]
    public async Task Without_a_role_map_domain_role_names_pass_through()
    {
        var verifier = new JwtAuthVerifier(Secret, "roles", new Dictionary<string, string>());
        var token = Mint(Secret, sub: "u42", name: "Rae", roles: ["Reviewer", "mystery-role"]);

        var verified = await verifier.Verify($"Bearer {token}");
        Assert.True(verified.IsOk, verified.Error?.Message);
        Assert.Equal([Role.Reviewer], verified.Value!.Roles);
    }

    [Fact]
    public async Task Sign_in_treats_the_password_as_the_jwt()
    {
        var verifier = new JwtAuthVerifier(Secret, "roles", new Dictionary<string, string>());
        var token = Mint(Secret, sub: "u42", name: "Rae", roles: ["Reviewer"]);

        var signedIn = await verifier.SignIn("ignored@kebab.local", token);
        Assert.True(signedIn.IsOk, signedIn.Error?.Message);
        Assert.Equal("u42", signedIn.Value!.Uid);
    }

    [Fact]
    public void Sidecar_requires_a_secret()
    {
        var error = Assert.Throws<InvalidOperationException>(() => JwtSidecar.Create(_ => null));
        Assert.Contains("KEBAB_JWT_SECRET", error.Message, StringComparison.Ordinal);
    }

    private static string Mint(
        string secret,
        string? sub,
        string name,
        IReadOnlyList<string> roles,
        DateTime? expires = null)
    {
        var claims = new List<Claim> { new("name", name) };
        if (sub is not null)
        {
            claims.Add(new Claim("sub", sub));
        }

        claims.AddRange(roles.Select(role => new Claim("roles", role)));
        var token = new JwtSecurityToken(
            claims: claims,
            notBefore: DateTime.UtcNow.AddHours(-3),
            expires: expires ?? DateTime.UtcNow.AddHours(1),
            signingCredentials: new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret)),
                SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}

using Kebab.Domain;
using Kebab.Infrastructure.Auth;
using Kebab.Infrastructure.MemoryAuth;
using Microsoft.Extensions.Configuration;

namespace Kebab.Api.Tests;

public sealed class TenantConfigTests
{
    [Fact]
    public void A_partial_palette_override_keeps_every_unnamed_default()
    {
        var configuration = Config(new()
        {
            ["KEBAB_TENANT_APP_TITLE"] = "Acme Docs",
            ["KEBAB_TENANT_THEME"] = """{"light":{"accent":"#ff0000"},"dark":{"accent":"#00ff00"}}""",
        });

        var tenant = Program.ResolveTenant(configuration);
        Assert.Equal("Acme Docs", tenant.AppTitle);
        Assert.Equal("#ff0000", tenant.Theme.Light.Accent);
        Assert.Equal("#00ff00", tenant.Theme.Dark.Accent);
        Assert.Equal(ThemeTokens.Light().Bg, tenant.Theme.Light.Bg);
        Assert.Equal(ThemeTokens.Dark().Bg, tenant.Theme.Dark.Bg);
    }

    [Fact]
    public void A_per_scheme_theme_override_beats_the_combined_theme()
    {
        var configuration = Config(new()
        {
            ["KEBAB_TENANT_THEME"] = """{"light":{"accent":"#111111","bg":"#222222"},"dark":{"accent":"#333333"}}""",
            ["KEBAB_TENANT_THEME_LIGHT"] = """{"accent":"#aaaaaa"}""",
            ["KEBAB_TENANT_THEME_DARK"] = """{"accent":"#bbbbbb"}""",
        });

        var tenant = Program.ResolveTenant(configuration);
        Assert.Equal("#aaaaaa", tenant.Theme.Light.Accent);
        Assert.Equal("#bbbbbb", tenant.Theme.Dark.Accent);
        Assert.Equal("#222222", tenant.Theme.Light.Bg);
    }

    [Fact]
    public void Unknown_theme_keys_are_ignored()
    {
        var configuration = Config(new()
        {
            ["KEBAB_TENANT_THEME_LIGHT"] = """{"notAToken":"#123456","accent":"#654321"}""",
        });

        var tenant = Program.ResolveTenant(configuration);
        Assert.Equal("#654321", tenant.Theme.Light.Accent);
        Assert.Equal(ThemeTokens.Light().Bg, tenant.Theme.Light.Bg);
    }

    [Fact]
    public void Non_string_theme_values_are_ignored()
    {
        var configuration = Config(new()
        {
            ["KEBAB_TENANT_THEME_LIGHT"] = """{"accent":42,"bg":null}""",
        });

        var tenant = Program.ResolveTenant(configuration);
        Assert.Equal(ThemeTokens.Light().Accent, tenant.Theme.Light.Accent);
        Assert.Equal(ThemeTokens.Light().Bg, tenant.Theme.Light.Bg);
    }

    [Fact]
    public void A_non_object_combined_theme_fails_at_startup()
    {
        var configuration = Config(new() { ["KEBAB_TENANT_THEME"] = """["not","an","object"]""" });
        Assert.Throws<InvalidOperationException>(() => Program.ResolveTenant(configuration));
    }

    [Fact]
    public void Jwt_without_a_secret_fails_at_startup()
    {
        var configuration = Config(new() { ["KEBAB_AUTH"] = "jwt" });
        Assert.Throws<InvalidOperationException>(() => Program.ResolveAuth(configuration, isDevelopment: true));
    }

    [Fact]
    public void A_malformed_static_token_map_fails_at_startup()
    {
        var configuration = Config(new()
        {
            ["KEBAB_AUTH"] = "static",
            ["KEBAB_DEV_TOKENS"] = "{not-json",
        });

        Assert.ThrowsAny<Exception>(() => Program.ResolveAuth(configuration, isDevelopment: true));
    }

    [Fact]
    public void Static_auth_without_tokens_falls_back_to_dev_tokens_only_in_development()
    {
        var configuration = Config(new() { ["KEBAB_AUTH"] = "static" });
        Assert.IsType<MemoryAuthVerifier>(Program.ResolveAuth(configuration, isDevelopment: true).Verifier);
    }

    [Fact]
    public void Static_auth_without_tokens_fails_at_startup_outside_development()
    {
        var configuration = Config(new() { ["KEBAB_AUTH"] = "static" });
        var refusal = Assert.Throws<InvalidOperationException>(
            () => Program.ResolveAuth(configuration, isDevelopment: false));
        Assert.Contains("KEBAB_DEV_TOKENS", refusal.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null, 1u)]
    [InlineData("0", 1u)]
    [InlineData("garbage", 1u)]
    [InlineData("3", 3u)]
    public void Merge_policy_min_approvals_clamps_to_at_least_one(string? raw, uint expected)
    {
        var settings = new Dictionary<string, string?>();
        if (raw is not null)
        {
            settings["KEBAB_MERGE_MIN_APPROVALS"] = raw;
        }

        Assert.Equal(expected, Program.ResolveMergePolicy(Config(settings)).MinApprovals);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("garbage", true)]
    [InlineData("false", false)]
    [InlineData("true", true)]
    public void Merge_policy_blocks_on_requested_changes_by_default(string? raw, bool expected)
    {
        var settings = new Dictionary<string, string?>();
        if (raw is not null)
        {
            settings["KEBAB_MERGE_BLOCK_ON_CHANGES"] = raw;
        }

        Assert.Equal(expected, Program.ResolveMergePolicy(Config(settings)).BlockOnChangesRequested);
    }

    [Fact]
    public void Session_tickets_use_a_development_secret_when_unset()
    {
        var tickets = Program.ResolveSessionTickets(Config(new()), isDevelopment: true);
        var issued = tickets.Issue(new Session("u1", "Rhea", [Role.Reader], "rhea@kebab.local"));
        Assert.True(tickets.Read(issued).IsOk);
    }

    [Fact]
    public void Session_tickets_require_a_secret_outside_development()
    {
        var refusal = Assert.Throws<InvalidOperationException>(
            () => Program.ResolveSessionTickets(Config(new()), isDevelopment: false));
        Assert.Contains("KEBAB_SESSION_SECRET", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Session_tickets_refuse_a_short_secret()
    {
        var configuration = Config(new() { ["KEBAB_SESSION_SECRET"] = "too-short" });
        Assert.Throws<InvalidOperationException>(
            () => Program.ResolveSessionTickets(configuration, isDevelopment: true));
    }

    private static IConfiguration Config(Dictionary<string, string?> settings) =>
        new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
}

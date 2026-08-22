using Microsoft.Extensions.Configuration;

namespace Kebab.Api.Tests;

public sealed class TenantConfigTests
{
    [Fact]
    public void A_partial_palette_override_keeps_every_unnamed_default()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["KEBAB_TENANT_APP_TITLE"] = "Acme Docs",
                ["KEBAB_TENANT_THEME"] = """{"light":{"accent":"#ff0000"},"dark":{"accent":"#00ff00"}}""",
            })
            .Build();

        var tenant = Program.ResolveTenant(configuration);
        Assert.Equal("Acme Docs", tenant.AppTitle);
        Assert.Equal("#ff0000", tenant.Theme.Light.Accent);
        Assert.Equal("#00ff00", tenant.Theme.Dark.Accent);
        Assert.Equal(ThemeTokens.Light().Bg, tenant.Theme.Light.Bg);
        Assert.Equal(ThemeTokens.Dark().Bg, tenant.Theme.Dark.Bg);
        Assert.Equal(25, tenant.Theme.Light.CssProperties().Count);
        Assert.Equal(25, tenant.Theme.Dark.CssProperties().Count);
        Assert.All(tenant.Theme.Light.CssProperties().Values, value => Assert.False(string.IsNullOrWhiteSpace(value)));
        Assert.All(tenant.Theme.Dark.CssProperties().Values, value => Assert.False(string.IsNullOrWhiteSpace(value)));
    }

    [Fact]
    public void Jwt_without_a_secret_fails_at_startup()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["KEBAB_AUTH"] = "jwt" })
            .Build();

        Assert.Throws<InvalidOperationException>(() => Program.ResolveAuth(configuration));
    }

    [Fact]
    public void A_malformed_static_token_map_fails_at_startup()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["KEBAB_AUTH"] = "static",
                ["KEBAB_DEV_TOKENS"] = "{not-json",
            })
            .Build();

        Assert.ThrowsAny<Exception>(() => Program.ResolveAuth(configuration));
    }
}

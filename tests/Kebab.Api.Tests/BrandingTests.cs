using Kebab.Domain;

namespace Kebab.Api.Tests;

public sealed class BrandingTests
{
    private static readonly TenantConfig Tenant = TenantConfig.Default();
    private static readonly IAssetStore Assets = new NoAssets();

    [Fact]
    public void Unset_overlay_falls_back_to_the_current_defaults()
    {
        var config = Branding.Resolve(Tenant, SiteAppearance.Empty, Assets);

        Assert.Equal(BrandingDefaults.KnowledgeBaseTitle, config.KnowledgeBaseTitle);
        Assert.Equal(BrandingDefaults.KnowledgeBaseLede, config.KnowledgeBaseLede);
    }

    [Fact]
    public void Copy_saved_as_the_retired_default_is_treated_as_unset()
    {
        var overlay = new SiteAppearance
        {
            KnowledgeBaseTitle = "Knowledge Base",
            KnowledgeBaseLede = "How-to guides generated from verified product walks.",
        };

        var config = Branding.Resolve(Tenant, overlay, Assets);

        Assert.Equal(BrandingDefaults.KnowledgeBaseTitle, config.KnowledgeBaseTitle);
        Assert.Equal(BrandingDefaults.KnowledgeBaseLede, config.KnowledgeBaseLede);
    }

    [Fact]
    public void Custom_copy_is_kept()
    {
        var overlay = new SiteAppearance
        {
            KnowledgeBaseTitle = "Playbooks",
            KnowledgeBaseLede = "Every workflow, written down.",
        };

        var config = Branding.Resolve(Tenant, overlay, Assets);

        Assert.Equal("Playbooks", config.KnowledgeBaseTitle);
        Assert.Equal("Every workflow, written down.", config.KnowledgeBaseLede);
    }

    private sealed class NoAssets : IAssetStore
    {
        public Task<Result<string, PortError>> Put(string key, byte[] bytes, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Result<byte[]?, PortError>> Get(string key, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public string UrlFor(string key) => $"/assets/{key}";
    }
}

using Kebab.Domain;

namespace Kebab.Api;

public static class BrandingDefaults
{
    public const string CompanyName = "Knowledge Base";
    public const string KnowledgeBaseNavTitle = "Knowledge Base";
    public const string ReviewNavTitle = "Review";
    public const string FeedbackNavTitle = "Feedback";
    public const string SettingsNavTitle = "Settings";
    public const string ControlNavTitle = "Control";
    public const string SignOutTitle = "Sign out";
    public const string NotificationsTitle = "Notifications";
    public const string NotificationsEmpty = "No notifications.";
    public const string NotificationsMarkAll = "Mark all read";
    public const string NotificationsViewAll = "View all notifications";
    public const string KnowledgeBaseTitle = "Articles";
    public const string KnowledgeBaseLede = "Verified step-by-step guides.";
    public const string ReviewTitle = "Review queue";
    public const string ReviewLede = "Revisions waiting on a human decision.";
    public const string FeedbackTitle = "Feedback";
    public const string FeedbackLede = "Reader comments and article requests.";
    public const string SettingsTitle = "Settings";
    public const string SettingsLede = "Your reviewer identity and how the knowledge base looks for you.";
}

public sealed record BrandingConfig(
    string AppTitle,
    string LogoText,
    string? LogoUrl,
    string DocIdPrefix,
    string? SupportContact,
    TenantTheme Theme,
    string CompanyName,
    string KnowledgeBaseNavTitle,
    string ReviewNavTitle,
    string FeedbackNavTitle,
    string SettingsNavTitle,
    string ControlNavTitle,
    string SignOutTitle,
    string NotificationsTitle,
    string NotificationsEmpty,
    string NotificationsMarkAll,
    string NotificationsViewAll,
    string KnowledgeBaseTitle,
    string KnowledgeBaseLede,
    string ReviewTitle,
    string ReviewLede,
    string FeedbackTitle,
    string FeedbackLede,
    string SettingsTitle,
    string SettingsLede,
    bool ShowKnowledgeBaseNav,
    bool ShowSideNav,
    bool ShowSaved,
    bool ShowSearch,
    bool ShowStale);

public static class Branding
{
    // Copy that shipped as the default before the redesign. Tenants that
    // saved the appearance form back then have these persisted verbatim;
    // they meant "the default", so the current default replaces them.
    private const string LegacyKnowledgeBaseTitle = "Knowledge Base";
    private const string LegacyKnowledgeBaseLede = "How-to guides generated from verified product walks.";

    /// <summary>An overlay value, unless it is unset or a retired default.</summary>
    private static string Current(string? overlay, string legacy, string fallback) =>
        overlay is null || string.Equals(overlay.Trim(), legacy, StringComparison.Ordinal) ? fallback : overlay;

    public static BrandingConfig Resolve(TenantConfig tenant, SiteAppearance overlay, IAssetStore assets)
    {
        overlay ??= SiteAppearance.Empty;
        var company = overlay.CompanyName ?? tenant.LogoText ?? BrandingDefaults.CompanyName;
        var logoUrl = overlay.LogoObjectKey is { Length: > 0 } key ? assets.UrlFor(key) : null;
        return new BrandingConfig(
            overlay.CompanyName ?? tenant.AppTitle,
            company,
            logoUrl,
            tenant.DocIdPrefix,
            tenant.SupportContact,
            tenant.Theme,
            company,
            overlay.KnowledgeBaseNavTitle ?? BrandingDefaults.KnowledgeBaseNavTitle,
            overlay.ReviewNavTitle ?? BrandingDefaults.ReviewNavTitle,
            overlay.FeedbackNavTitle ?? BrandingDefaults.FeedbackNavTitle,
            overlay.SettingsNavTitle ?? BrandingDefaults.SettingsNavTitle,
            overlay.ControlNavTitle ?? BrandingDefaults.ControlNavTitle,
            overlay.SignOutTitle ?? BrandingDefaults.SignOutTitle,
            overlay.NotificationsTitle ?? BrandingDefaults.NotificationsTitle,
            overlay.NotificationsEmpty ?? BrandingDefaults.NotificationsEmpty,
            overlay.NotificationsMarkAll ?? BrandingDefaults.NotificationsMarkAll,
            overlay.NotificationsViewAll ?? BrandingDefaults.NotificationsViewAll,
            Current(overlay.KnowledgeBaseTitle, LegacyKnowledgeBaseTitle, BrandingDefaults.KnowledgeBaseTitle),
            Current(overlay.KnowledgeBaseLede, LegacyKnowledgeBaseLede, BrandingDefaults.KnowledgeBaseLede),
            overlay.ReviewTitle ?? BrandingDefaults.ReviewTitle,
            overlay.ReviewLede ?? BrandingDefaults.ReviewLede,
            overlay.FeedbackTitle ?? BrandingDefaults.FeedbackTitle,
            overlay.FeedbackLede ?? BrandingDefaults.FeedbackLede,
            overlay.SettingsTitle ?? BrandingDefaults.SettingsTitle,
            overlay.SettingsLede ?? BrandingDefaults.SettingsLede,
            overlay.ShowKnowledgeBaseNav ?? true,
            overlay.ShowSideNav ?? true,
            overlay.ShowSaved ?? true,
            overlay.ShowSearch ?? true,
            overlay.ShowStale ?? true);
    }
}

public sealed record AppearanceEditorDto(SiteAppearance Overlay, BrandingConfig Resolved);

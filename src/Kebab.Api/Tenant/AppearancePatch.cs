using Kebab.Domain;

namespace Kebab.Api;

/// <summary>
/// A merge patch over the tenant's appearance overlay. Absent keeps what is
/// stored, null clears the override so the compiled default shows through.
///
/// The whole-record PUT this replaces meant the Control page had to send all
/// twenty-four fields on every save, so two operators editing different tabs
/// overwrote each other, and the last one to press Save decided the lot.
/// </summary>
public sealed record AppearancePatchBody
{
    public Patched<string> CompanyName { get; init; }
    public Patched<string> KnowledgeBaseNavTitle { get; init; }
    public Patched<string> ReviewNavTitle { get; init; }
    public Patched<string> FeedbackNavTitle { get; init; }
    public Patched<string> SettingsNavTitle { get; init; }
    public Patched<string> ControlNavTitle { get; init; }
    public Patched<string> SignOutTitle { get; init; }
    public Patched<string> NotificationsTitle { get; init; }
    public Patched<string> NotificationsEmpty { get; init; }
    public Patched<string> NotificationsMarkAll { get; init; }
    public Patched<string> NotificationsViewAll { get; init; }
    public Patched<string> KnowledgeBaseTitle { get; init; }
    public Patched<string> KnowledgeBaseLede { get; init; }
    public Patched<string> ReviewTitle { get; init; }
    public Patched<string> ReviewLede { get; init; }
    public Patched<string> FeedbackTitle { get; init; }
    public Patched<string> FeedbackLede { get; init; }
    public Patched<string> SettingsTitle { get; init; }
    public Patched<string> SettingsLede { get; init; }
    public Patched<bool?> ShowKnowledgeBaseNav { get; init; }
    public Patched<bool?> ShowSideNav { get; init; }
    public Patched<bool?> ShowSaved { get; init; }
    public Patched<bool?> ShowSearch { get; init; }
    public Patched<bool?> ShowStale { get; init; }

    /// <summary>
    /// The stored overlay with this patch applied. The logo key is not here on
    /// purpose: it names an uploaded object, and only the upload route may
    /// move it.
    /// </summary>
    public SiteAppearance Onto(SiteAppearance stored) =>
        SiteAppearance.Normalized(new SiteAppearance
        {
            LogoObjectKey = stored.LogoObjectKey,
            CompanyName = CompanyName.Or(stored.CompanyName),
            KnowledgeBaseNavTitle = KnowledgeBaseNavTitle.Or(stored.KnowledgeBaseNavTitle),
            ReviewNavTitle = ReviewNavTitle.Or(stored.ReviewNavTitle),
            FeedbackNavTitle = FeedbackNavTitle.Or(stored.FeedbackNavTitle),
            SettingsNavTitle = SettingsNavTitle.Or(stored.SettingsNavTitle),
            ControlNavTitle = ControlNavTitle.Or(stored.ControlNavTitle),
            SignOutTitle = SignOutTitle.Or(stored.SignOutTitle),
            NotificationsTitle = NotificationsTitle.Or(stored.NotificationsTitle),
            NotificationsEmpty = NotificationsEmpty.Or(stored.NotificationsEmpty),
            NotificationsMarkAll = NotificationsMarkAll.Or(stored.NotificationsMarkAll),
            NotificationsViewAll = NotificationsViewAll.Or(stored.NotificationsViewAll),
            KnowledgeBaseTitle = KnowledgeBaseTitle.Or(stored.KnowledgeBaseTitle),
            KnowledgeBaseLede = KnowledgeBaseLede.Or(stored.KnowledgeBaseLede),
            ReviewTitle = ReviewTitle.Or(stored.ReviewTitle),
            ReviewLede = ReviewLede.Or(stored.ReviewLede),
            FeedbackTitle = FeedbackTitle.Or(stored.FeedbackTitle),
            FeedbackLede = FeedbackLede.Or(stored.FeedbackLede),
            SettingsTitle = SettingsTitle.Or(stored.SettingsTitle),
            SettingsLede = SettingsLede.Or(stored.SettingsLede),
            ShowKnowledgeBaseNav = ShowKnowledgeBaseNav.Or(stored.ShowKnowledgeBaseNav),
            ShowSideNav = ShowSideNav.Or(stored.ShowSideNav),
            ShowSaved = ShowSaved.Or(stored.ShowSaved),
            ShowSearch = ShowSearch.Or(stored.ShowSearch),
            ShowStale = ShowStale.Or(stored.ShowStale),
        });
}

namespace Kebab.Domain;

/// <summary>
/// Operator overlays for white-label copy and KB chrome. Null means "use the
/// compiled default". Persisted as one document so a missing row is a no-op.
/// </summary>
public sealed class SiteAppearance
{
    public static SiteAppearance Empty { get; } = new();

    public string? CompanyName { get; set; }
    public string? LogoObjectKey { get; set; }
    public string? KnowledgeBaseNavTitle { get; set; }
    public string? ReviewNavTitle { get; set; }
    public string? FeedbackNavTitle { get; set; }
    public string? SettingsNavTitle { get; set; }
    public string? ControlNavTitle { get; set; }
    public string? SignOutTitle { get; set; }
    public string? NotificationsTitle { get; set; }
    public string? NotificationsEmpty { get; set; }
    public string? NotificationsMarkAll { get; set; }
    public string? NotificationsViewAll { get; set; }
    public string? KnowledgeBaseTitle { get; set; }
    public string? KnowledgeBaseLede { get; set; }
    public string? ReviewTitle { get; set; }
    public string? ReviewLede { get; set; }
    public string? FeedbackTitle { get; set; }
    public string? FeedbackLede { get; set; }
    public string? SettingsTitle { get; set; }
    public string? SettingsLede { get; set; }
    public bool? ShowKnowledgeBaseNav { get; set; }
    public bool? ShowSideNav { get; set; }
    public bool? ShowSaved { get; set; }
    public bool? ShowSearch { get; set; }
    public bool? ShowStale { get; set; }

    public static SiteAppearance Normalized(SiteAppearance incoming)
    {
        return new SiteAppearance
        {
            CompanyName = BlankToNull(incoming.CompanyName),
            LogoObjectKey = BlankToNull(incoming.LogoObjectKey),
            KnowledgeBaseNavTitle = BlankToNull(incoming.KnowledgeBaseNavTitle),
            ReviewNavTitle = BlankToNull(incoming.ReviewNavTitle),
            FeedbackNavTitle = BlankToNull(incoming.FeedbackNavTitle),
            SettingsNavTitle = BlankToNull(incoming.SettingsNavTitle),
            ControlNavTitle = BlankToNull(incoming.ControlNavTitle),
            SignOutTitle = BlankToNull(incoming.SignOutTitle),
            NotificationsTitle = BlankToNull(incoming.NotificationsTitle),
            NotificationsEmpty = BlankToNull(incoming.NotificationsEmpty),
            NotificationsMarkAll = BlankToNull(incoming.NotificationsMarkAll),
            NotificationsViewAll = BlankToNull(incoming.NotificationsViewAll),
            KnowledgeBaseTitle = BlankToNull(incoming.KnowledgeBaseTitle),
            KnowledgeBaseLede = BlankToNull(incoming.KnowledgeBaseLede),
            ReviewTitle = BlankToNull(incoming.ReviewTitle),
            ReviewLede = BlankToNull(incoming.ReviewLede),
            FeedbackTitle = BlankToNull(incoming.FeedbackTitle),
            FeedbackLede = BlankToNull(incoming.FeedbackLede),
            SettingsTitle = BlankToNull(incoming.SettingsTitle),
            SettingsLede = BlankToNull(incoming.SettingsLede),
            ShowKnowledgeBaseNav = incoming.ShowKnowledgeBaseNav,
            ShowSideNav = incoming.ShowSideNav,
            ShowSaved = incoming.ShowSaved,
            ShowSearch = incoming.ShowSearch,
            ShowStale = incoming.ShowStale,
        };
    }

    private static string? BlankToNull(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public interface IAppearanceRepository
{
    Task<Result<SiteAppearance, PortError>> Load();

    Task<Result<SiteAppearance, PortError>> Save(SiteAppearance appearance);
}

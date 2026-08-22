namespace Kebab.Contract;

/// <summary>
/// The single wire vocabulary for notification channels inside the Contract
/// layer. Kebab.Contract deliberately has no reference to Kebab.Domain, so the
/// strings live here once instead of being re-hardcoded per call site.
/// </summary>
internal static class ChannelVocabulary
{
    public const string Email = "email";
    public const string Sms = "sms";
    public const string Slack = "slack";

    public static readonly string[] All = [Email, Sms, Slack];

    public static string Label(string channel) =>
        channel switch
        {
            Email => "Email",
            Sms => "Text message",
            Slack => "Slack",
            _ => channel,
        };
}

/// <summary>
/// The single wire vocabulary for standards-citation claims inside the
/// Contract layer.
/// </summary>
internal static class ClaimVocabulary
{
    public const string Supports = "supports";
    public const string Enables = "enables";
    public const string ProvidesEvidenceFor = "provides-evidence-for";

    public static readonly string[] All = [Supports, Enables, ProvidesEvidenceFor];

    public static string Wire(this CitationClaim claim) =>
        claim switch
        {
            CitationClaim.Enables => Enables,
            CitationClaim.ProvidesEvidenceFor => ProvidesEvidenceFor,
            _ => Supports,
        };

    public static CitationClaim Parse(string? value) =>
        value switch
        {
            Enables => CitationClaim.Enables,
            ProvidesEvidenceFor => CitationClaim.ProvidesEvidenceFor,
            _ => CitationClaim.Supports,
        };
}

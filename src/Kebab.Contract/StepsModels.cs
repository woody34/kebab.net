namespace Kebab.Contract;

public sealed record ArticleVideoProvenance(
    string AdapterVersion,
    string ArgoVersion,
    string TtsEngine,
    string TtsModel,
    string? TtsModelRevision,
    string Voice,
    string SourceFilename,
    string SourceSha256);

public sealed record ArticleVideo(
    string Filename,
    string? Caption,
    bool? Narrated,
    string? CaptionsFilename,
    string? CaptionsLanguage,
    string? CaptionsLabel,
    ArticleVideoProvenance? Provenance);

public enum CitationClaim
{
    Supports,
    Enables,
    ProvidesEvidenceFor,
}

public sealed record StepNotification(
    string Channel,
    string? TemplateId,
    string? Subject,
    string RecipientRole,
    string PayloadFilename);

public sealed record StandardCitation(string Reference, CitationClaim Claim, string? Note);

public sealed record ArticleStep(
    string? Id,
    string Label,
    string ScreenshotFilename,
    string? Caption,
    string? Narration,
    string? ComplianceNote,
    double? StartMs,
    IReadOnlyList<StepNotification>? Notifications,
    IReadOnlyList<StandardCitation>? Standards);

public sealed record ArticleStepsJson(
    string Title,
    string Audience,
    string Slug,
    string Category,
    string? FeatureFlag,
    IReadOnlyList<string>? Tags,
    string Version,
    string LastReviewed,
    string Overview,
    IReadOnlyList<string>? Prerequisites,
    string? ComplianceNote,
    string? WhatsNext,
    string? SourceRunId,
    ArticleVideo? Video,
    IReadOnlyList<string>? RelatedSlugs,
    IReadOnlyList<StandardCitation>? Standards,
    IReadOnlyList<ArticleStep> Steps);

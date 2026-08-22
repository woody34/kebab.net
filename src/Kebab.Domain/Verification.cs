namespace Kebab.Domain;

public enum VerificationOutcome
{
    Passed,
    Failed,
    Skipped,
}

public static class VerificationOutcomes
{
    public static string Label(this VerificationOutcome outcome) =>
        outcome switch
        {
            VerificationOutcome.Passed => "passed",
            VerificationOutcome.Failed => "failed",
            VerificationOutcome.Skipped => "skipped",
            _ => throw new ArgumentOutOfRangeException(nameof(outcome), outcome, null),
        };

    public static VerificationOutcome? Parse(string value) =>
        value switch
        {
            "passed" => VerificationOutcome.Passed,
            "failed" => VerificationOutcome.Failed,
            "skipped" => VerificationOutcome.Skipped,
            _ => null,
        };
}

public sealed record VerificationEntry(
    string Slug,
    VerificationOutcome Outcome,
    string? RunId,
    string ReportedAt);

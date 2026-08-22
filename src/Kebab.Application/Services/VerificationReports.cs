using System.Text.Json;
using Kebab.Domain;

namespace Kebab.Application;

public static class VerificationReports
{
    /// <summary>
    /// Parses a machine verification report. Only runId and results are read;
    /// a client-supplied reportedAt is ignored — the service stamps its own
    /// clock when recording.
    /// </summary>
    public static Result<VerificationReport, string> Parse(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            return Result<VerificationReport, string>.Err("verification report must be an object");
        }

        string? runId = null;
        if (root.TryGetProperty("runId", out var run))
        {
            if (run.ValueKind == JsonValueKind.Null)
            {
                runId = null;
            }
            else if (run.ValueKind != JsonValueKind.String || (run.GetString()?.Length ?? 0) > 512)
            {
                return Result<VerificationReport, string>.Err("Field \"runId\" must be a string of at most 512 characters");
            }
            else
            {
                runId = run.GetString();
            }
        }

        if (!root.TryGetProperty("results", out var results) || results.ValueKind != JsonValueKind.Array)
        {
            return Result<VerificationReport, string>.Err("Field \"results\" must be an array");
        }

        var count = results.GetArrayLength();
        if (count is < 1 or > 500)
        {
            return Result<VerificationReport, string>.Err("Field \"results\" must contain between 1 and 500 entries");
        }

        var parsed = new List<VerificationResult>();
        var index = 0;
        foreach (var entry in results.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object)
            {
                return Result<VerificationReport, string>.Err($"Field \"results[{index}]\" must be an object");
            }

            var slug = entry.TryGetProperty("slug", out var slugValue) ? slugValue.GetString() : null;
            if (string.IsNullOrEmpty(slug) || slug.Length > 512 || !slug.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-'))
            {
                return Result<VerificationReport, string>.Err($"Field \"results[{index}].slug\" must be a path-safe string of at most 512 characters");
            }

            var outcome = entry.TryGetProperty("outcome", out var outcomeValue) ? outcomeValue.GetString() : null;
            if (outcome is not ("passed" or "failed" or "skipped"))
            {
                return Result<VerificationReport, string>.Err($"Field \"results[{index}].outcome\" must be one of: passed, failed, skipped");
            }

            parsed.Add(new VerificationResult(slug, outcome));
            index++;
        }

        return Result<VerificationReport, string>.Ok(new VerificationReport(runId, parsed));
    }
}

using Kebab.Domain;

namespace Kebab.Application;

public sealed record VerificationReport(string? RunId, IReadOnlyList<VerificationResult> Results);

public sealed record VerificationResult(string Slug, string Outcome);

public sealed class VerificationService(IVerificationRepository verifications, IEventPublisher events)
{
    private readonly EventAnnouncer _events = new(events);

    public async Task<Result<int, PortError>> Record(VerificationReport report)
    {
        var recorded = 0;
        // reportedAt is stamped server-side; a client-supplied value never
        // reaches the entry (see VerificationReports.Parse).
        var at = Clock.Now();
        foreach (var result in report.Results)
        {
            var outcome = VerificationOutcomes.Parse(result.Outcome);
            if (outcome is null)
            {
                continue;
            }

            var entry = new VerificationEntry(result.Slug, outcome.Value, report.RunId, at);
            var saved = await verifications.Record(entry);
            if (!saved.IsOk)
            {
                return Result<int, PortError>.Err(saved.Error!);
            }

            await _events.Announce(EventAnnouncer.Verification(entry));
            recorded++;
        }

        return Result<int, PortError>.Ok(recorded);
    }

    public Task<Result<VerificationEntry?, PortError>> FindBySlug(string slug) => verifications.FindBySlug(slug);
}

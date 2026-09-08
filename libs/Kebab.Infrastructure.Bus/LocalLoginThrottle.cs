using System.Globalization;
using Kebab.Domain;

namespace Kebab.Infrastructure.Bus;

/// <summary>
/// The counters one process can see. Shared for a topology where a single data
/// sidecar answers for every API instance; per-instance, and therefore worth
/// only what one instance's budget is worth, where each instance keeps its own.
/// The Mongo store is the one that holds across replicas.
/// </summary>
public sealed class LocalLoginThrottle : ILoginThrottle
{
    private readonly object _gate = new();
    private readonly Dictionary<string, LoginAttempts> _attempts = [];

    public Task<Result<string?, PortError>> RefusedUntil(IReadOnlyList<string> subjects, string now)
    {
        lock (_gate)
        {
            return Task.FromResult(Result<string?, PortError>.Ok(
                Soonest(subjects, Parse(now), LoginThrottlePolicy.Default)));
        }
    }

    public Task<Result<string?, PortError>> Fail(
        IReadOnlyList<string> subjects,
        string now,
        LoginThrottlePolicy policy)
    {
        var at = Parse(now);
        lock (_gate)
        {
            foreach (var subject in subjects)
            {
                var current = Live(subject, at, policy);
                var failures = (current?.Failures ?? 0) + 1;
                var first = current?.FirstFailureAt ?? now;
                // A refusal already standing is left where it is rather than
                // pushed out by every further attempt. Sliding it would let an
                // attacker keep the owner locked out indefinitely, and buys
                // nothing: the attempts are being refused either way.
                var refused = current is not null && Refused(current, at)
                    ? current.RefusedUntil
                    : failures >= policy.MaxFailures
                        ? Format(at.Add(policy.Refusal))
                        : null;
                _attempts[subject] = new LoginAttempts(subject, failures, first, refused);
            }

            return Task.FromResult(Result<string?, PortError>.Ok(Soonest(subjects, at, policy)));
        }
    }

    public Task<Result<int, PortError>> Succeed(IReadOnlyList<string> subjects)
    {
        lock (_gate)
        {
            var cleared = subjects.Count(_attempts.Remove);
            return Task.FromResult(Result<int, PortError>.Ok(cleared));
        }
    }

    /// <summary>The record if it still counts, or null once its window has run out.</summary>
    private LoginAttempts? Live(string subject, DateTimeOffset at, LoginThrottlePolicy policy)
    {
        if (!_attempts.TryGetValue(subject, out var stored))
        {
            return null;
        }

        // A refusal outlives its window: expiring the count while the lockout
        // stands would hand the budget straight back.
        if (Refused(stored, at))
        {
            return stored;
        }

        return Parse(stored.FirstFailureAt).Add(policy.Window) > at ? stored : null;
    }

    private string? Soonest(IReadOnlyList<string> subjects, DateTimeOffset at, LoginThrottlePolicy policy) =>
        subjects
            .Select(subject => Live(subject, at, policy))
            .Where(stored => stored is not null && Refused(stored, at))
            .Select(stored => stored!.RefusedUntil!)
            .OrderByDescending(until => until, StringComparer.Ordinal)
            .FirstOrDefault();

    private static bool Refused(LoginAttempts stored, DateTimeOffset at) =>
        stored.RefusedUntil is { } until && Parse(until) > at;

    private static DateTimeOffset Parse(string value) =>
        DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal);

    private static string Format(DateTimeOffset value) =>
        value.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);
}

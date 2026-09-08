namespace Kebab.Domain;

/// <summary>
/// How many failures a subject has run up, and until when it is refused.
/// A subject is an account or a client address, never a password.
/// </summary>
public sealed record LoginAttempts(
    string Subject,
    int Failures,
    string FirstFailureAt,
    string? RefusedUntil);

/// <summary>
/// What counts as too many. Deliberately generous: this is here to bound an
/// attacker's rate and the server's hashing work, not to lock a person out of
/// their own account for fat-fingering a password twice.
/// </summary>
public sealed record LoginThrottlePolicy(int MaxFailures, TimeSpan Window, TimeSpan Refusal)
{
    public static readonly LoginThrottlePolicy Default =
        new(MaxFailures: 10, Window: TimeSpan.FromMinutes(15), Refusal: TimeSpan.FromMinutes(15));
}

/// <summary>
/// Bounded sign-in attempts, counted somewhere every instance can see. An
/// in-process counter would hand each replica its own budget, and an attacker
/// the sum of them.
///
/// Asked before a password is checked, so exceeding the limit costs a lookup
/// rather than a hash: the work an anonymous caller can ask for is the point,
/// not just the guessing.
/// </summary>
public interface ILoginThrottle
{
    /// <summary>
    /// The time these subjects are refused until, or null. Several subjects
    /// because one attacker against many accounts and many attackers against
    /// one account are different shapes, and the soonest refusal wins.
    /// </summary>
    Task<Result<string?, PortError>> RefusedUntil(IReadOnlyList<string> subjects, string now);

    /// <summary>
    /// Count a failure against every subject; answers the new refusal, if any.
    /// The policy travels with the call so the thresholds are configured where
    /// the app is, not separately in every store that does the counting.
    /// </summary>
    Task<Result<string?, PortError>> Fail(
        IReadOnlyList<string> subjects,
        string now,
        LoginThrottlePolicy policy);

    /// <summary>A sign-in worked: forget the history so the next mistake starts fresh.</summary>
    Task<Result<int, PortError>> Succeed(IReadOnlyList<string> subjects);
}

/// <summary>The subjects one sign-in attempt is counted against.</summary>
public static class LoginSubjects
{
    /// <summary>
    /// Normalized, so casing and stray whitespace cannot buy a fresh budget.
    /// Not the password, and not anything that would put one in a log.
    /// </summary>
    public static string Account(string? email) =>
        "account:" + (email ?? string.Empty).Trim().ToLowerInvariant();

    public static string Client(string? address) =>
        "client:" + (string.IsNullOrWhiteSpace(address) ? "unknown" : address);
}

namespace Kebab.Domain;

/// <summary>
/// A sign-in that is still good. The cookie names one of these rather than
/// being one, so removing the record ends the session for every instance at
/// once, which is what a self-contained signed ticket could never do.
/// </summary>
public sealed record LiveSession(
    string Id,
    string Uid,
    IReadOnlyList<Role> Roles,
    string IssuedAt,
    string ExpiresAt);

/// <summary>
/// Where live sessions are kept. In the data store rather than a process,
/// because a session revoked on one replica has to be revoked on all of them.
/// </summary>
public interface ISessionRegistry
{
    /// <summary>Record a sign-in.</summary>
    Task<Result<LiveSession, PortError>> Open(LiveSession session);

    /// <summary>The session if it is still live at <paramref name="now"/>, else null.</summary>
    Task<Result<LiveSession?, PortError>> Find(string id, string now);

    /// <summary>End one session. Logout.</summary>
    Task<Result<int, PortError>> Revoke(string id);

    /// <summary>
    /// End every session a person has. Deletion, password reset, and any
    /// change of privilege that should not wait for a cookie to expire.
    /// </summary>
    Task<Result<int, PortError>> RevokeAllFor(string uid);
}

/// <summary>
/// Looking a person up by id, to answer "what are they allowed to do now"
/// rather than "what were they allowed to do when they signed in".
///
/// Optional: an auth backend that cannot answer it leaves the roles recorded
/// at sign-in standing, which is a weaker guarantee and is documented as such.
/// </summary>
public interface IAccountDirectory
{
    Task<Result<Session?, AuthError>> Find(string uid);
}

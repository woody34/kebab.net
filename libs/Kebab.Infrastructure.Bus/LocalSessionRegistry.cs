using System.Globalization;
using Kebab.Domain;

namespace Kebab.Infrastructure.Bus;

/// <summary>Live sessions for the in-memory store and the loopback bus.</summary>
public sealed class LocalSessionRegistry : ISessionRegistry
{
    private readonly object _gate = new();
    private readonly Dictionary<string, LiveSession> _sessions = [];

    public Task<Result<LiveSession, PortError>> Open(LiveSession session)
    {
        lock (_gate)
        {
            _sessions[session.Id] = session;
            return Task.FromResult(Result<LiveSession, PortError>.Ok(session));
        }
    }

    public Task<Result<LiveSession?, PortError>> Find(string id, string now)
    {
        lock (_gate)
        {
            if (!_sessions.TryGetValue(id, out var session))
            {
                return Task.FromResult(Result<LiveSession?, PortError>.Ok(null));
            }

            // Expiry is enforced here as well as on the ticket, so a store that
            // has not swept yet cannot outlive the lifetime.
            if (Instant(session.ExpiresAt) <= Instant(now))
            {
                _sessions.Remove(id);
                return Task.FromResult(Result<LiveSession?, PortError>.Ok(null));
            }

            return Task.FromResult(Result<LiveSession?, PortError>.Ok(session));
        }
    }

    private static DateTimeOffset Instant(string value) =>
        DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal);

    public Task<Result<int, PortError>> Revoke(string id)
    {
        lock (_gate)
        {
            return Task.FromResult(Result<int, PortError>.Ok(_sessions.Remove(id) ? 1 : 0));
        }
    }

    public Task<Result<int, PortError>> RevokeAllFor(string uid)
    {
        lock (_gate)
        {
            var doomed = _sessions
                .Where(entry => string.Equals(entry.Value.Uid, uid, StringComparison.Ordinal))
                .Select(entry => entry.Key)
                .ToList();
            foreach (var id in doomed)
            {
                _sessions.Remove(id);
            }

            return Task.FromResult(Result<int, PortError>.Ok(doomed.Count));
        }
    }
}

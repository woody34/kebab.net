using System.Collections.Concurrent;

namespace Kebab.Infrastructure.Bus;

public sealed class LoopbackMessageBus : IMessageBus
{
    private readonly ConcurrentDictionary<string, BusReplyHandler> _replies = new(StringComparer.Ordinal);
    private readonly object _gate = new();
    private readonly List<(string Pattern, BusHandler Handler)> _subscribers = [];

    public IDisposable Reply(string subject, BusReplyHandler handler)
    {
        if (!_replies.TryAdd(subject, handler))
        {
            throw new InvalidOperationException($"A reply handler is already registered for \"{subject}\".");
        }

        return new Unsubscriber(() => _replies.TryRemove(subject, out _));
    }

    public IDisposable Subscribe(string subject, BusHandler handler)
    {
        lock (_gate)
        {
            _subscribers.Add((subject, handler));
        }

        return new Unsubscriber(() =>
        {
            lock (_gate)
            {
                _subscribers.RemoveAll(candidate =>
                    ReferenceEquals(candidate.Handler, handler) && candidate.Pattern == subject);
            }
        });
    }

    public async Task<ReadOnlyMemory<byte>> Request(
        string subject,
        ReadOnlyMemory<byte> payload,
        CancellationToken cancellationToken = default)
    {
        if (!_replies.TryGetValue(subject, out var handler))
        {
            handler = Wildcard(subject);
            if (handler is null)
            {
                throw new InvalidOperationException($"No reply handler for \"{subject}\".");
            }
        }

        return await handler(payload, cancellationToken);
    }

    public async Task Publish(
        string subject,
        ReadOnlyMemory<byte> payload,
        CancellationToken cancellationToken = default)
    {
        List<BusHandler> matched;
        lock (_gate)
        {
            matched = _subscribers
                .Where(subscriber => Matches(subscriber.Pattern, subject))
                .Select(subscriber => subscriber.Handler)
                .ToList();
        }

        foreach (var handler in matched)
        {
            await handler(subject, payload, cancellationToken);
        }
    }

    /// <summary>
    /// Exact match, or a trailing <c>.&gt;</c> that matches one or more remaining tokens.
    /// </summary>
    internal static bool Matches(string pattern, string subject)
    {
        if (pattern == subject)
        {
            return true;
        }

        if (pattern.EndsWith(".>", StringComparison.Ordinal))
        {
            var prefix = pattern[..^1];
            return subject.StartsWith(prefix, StringComparison.Ordinal) && subject.Length > prefix.Length;
        }

        return false;
    }

    private BusReplyHandler? Wildcard(string subject)
    {
        foreach (var (pattern, handler) in _replies)
        {
            if (pattern != subject && Matches(pattern, subject))
            {
                return handler;
            }
        }

        return null;
    }

    private sealed class Unsubscriber(Action unsubscribe) : IDisposable
    {
        private int _done;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _done, 1) == 0)
            {
                unsubscribe();
            }
        }
    }
}

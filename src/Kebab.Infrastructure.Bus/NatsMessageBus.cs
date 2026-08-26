using Kebab.Domain;
using Microsoft.Extensions.Hosting;
using NATS.Client.Core;

namespace Kebab.Infrastructure.Bus;

/// <summary>
/// Brokered request-reply and publish. The API produces; data, object, and
/// auth sidecars consume <c>kebab.data.*</c>, <c>kebab.objects.*</c>, and
/// <c>kebab.auth.*</c>.
/// </summary>
public sealed class NatsMessageBus : IMessageBus, IHostedService, IAsyncDisposable, IDisposable
{
    internal const int MissingSidecarAttempts = 4;
    internal static readonly TimeSpan MissingSidecarRetry = TimeSpan.FromMilliseconds(200);

    private static readonly NatsRawSerializer<byte[]> Bytes = NatsRawSerializer<byte[]>.Default;
    private readonly string _url;
    private readonly bool _retryOnInitialConnect;
    private readonly SemaphoreSlim _connect = new(1, 1);
    private readonly List<IDisposable> _bindings = [];
    private NatsConnection? _connection;
    private int _disposed;

    public NatsMessageBus(string url, bool retryOnInitialConnect = false)
    {
        _url = url;
        _retryOnInitialConnect = retryOnInitialConnect;
    }

    public Task StartAsync(CancellationToken cancellationToken) => Connect(cancellationToken);

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        await DisposeAsync();
    }

    public IDisposable Reply(string subject, BusReplyHandler handler) =>
        Bind(subject, BusSubjects.QueueGroup(subject), async (msg, cancellationToken) =>
        {
            ReadOnlyMemory<byte> reply;
            try
            {
                reply = await handler(msg.Data ?? [], cancellationToken);
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                reply = BusReply.Fail("unknown", new PortError.Backend(error.Message));
            }

            try
            {
                await msg.ReplyAsync(
                    reply.ToArray(),
                    serializer: Bytes,
                    cancellationToken: cancellationToken);
            }
            catch (NatsException) when (string.IsNullOrEmpty(msg.ReplyTo))
            {
                // Publish-only traffic has no inbox.
            }
        });

    public IDisposable Subscribe(string subject, BusHandler handler) =>
        Bind(subject, queueGroup: null, async (msg, cancellationToken) =>
            await handler(msg.Subject, msg.Data ?? [], cancellationToken));

    public async Task<ReadOnlyMemory<byte>> Request(
        string subject,
        ReadOnlyMemory<byte> payload,
        CancellationToken cancellationToken = default)
    {
        var connection = await Connection(cancellationToken);
        var bytes = payload.ToArray();
        Exception? last = null;
        for (var attempt = 1; attempt <= MissingSidecarAttempts; attempt++)
        {
            try
            {
                var reply = await connection.RequestAsync<byte[], byte[]>(
                    subject,
                    bytes,
                    requestSerializer: Bytes,
                    replySerializer: Bytes,
                    replyOpts: new NatsSubOpts { ThrowIfNoResponders = true },
                    cancellationToken: cancellationToken);
                if (reply.HasNoResponders)
                {
                    throw new NatsNoRespondersException();
                }

                return reply.Data ?? [];
            }
            catch (Exception error) when (error is not OperationCanceledException && IsNoResponders(error))
            {
                last = error;
                if (attempt == MissingSidecarAttempts)
                {
                    break;
                }

                await Task.Delay(MissingSidecarRetry, cancellationToken);
            }
            catch (Exception error) when (error is not OperationCanceledException && IsNoReply(error))
            {
                throw new InvalidOperationException(MissingSidecar(subject), error);
            }
        }

        throw new InvalidOperationException(MissingSidecar(subject), last);
    }

    public async Task Publish(
        string subject,
        ReadOnlyMemory<byte> payload,
        CancellationToken cancellationToken = default)
    {
        var connection = await Connection(cancellationToken);
        await connection.PublishAsync(
            subject,
            payload.ToArray(),
            serializer: Bytes,
            cancellationToken: cancellationToken);
    }

    public void Dispose() => DisposeAsync().AsTask().GetAwaiter().GetResult();

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        IDisposable[] bindings;
        lock (_bindings)
        {
            bindings = [.. _bindings];
            _bindings.Clear();
        }

        foreach (var binding in bindings)
        {
            binding.Dispose();
        }

        if (_connection is { } connection)
        {
            await connection.DisposeAsync();
            _connection = null;
        }

        _connect.Dispose();
    }

    internal static bool IsMissingSidecar(Exception error) =>
        IsNoResponders(error) || IsNoReply(error);

    internal static bool IsNoResponders(Exception error) =>
        Matches(error, current =>
            current is NatsNoRespondersException
            || current.Message.Contains("No responders", StringComparison.OrdinalIgnoreCase)
            || current.Message.Contains("No sidecar", StringComparison.Ordinal));

    internal static bool IsNoReply(Exception error) =>
        Matches(error, current =>
            current is NatsNoReplyException
            || current.Message.Contains("No reply received", StringComparison.Ordinal));

    private static bool Matches(Exception error, Func<Exception, bool> test)
    {
        for (var current = error; current is not null; current = current.InnerException)
        {
            if (test(current))
            {
                return true;
            }
        }

        return false;
    }

    internal static string MissingSidecar(string subject) =>
        $"No sidecar is subscribed to \"{subject}\". Start docker compose so the matching data, object, or auth sidecar is running.";

    internal static NatsOpts Options(string url, bool retryOnInitialConnect) =>
        NatsOpts.Default with
        {
            Url = url,
            Name = "kebab",
            ConnectTimeout = TimeSpan.FromSeconds(retryOnInitialConnect ? 10 : 2),
            RequestTimeout = TimeSpan.FromSeconds(30),
            RetryOnInitialConnect = retryOnInitialConnect,
            // Direct is the NATS.Net 3 default. It correlates replies on a
            // connection-level inbox interceptor; two connections (host API
            // and a compose sidecar) can accept the request and still never
            // deliver the reply, which surfaces as a 30s "No reply received".
            RequestReplyMode = NatsRequestReplyMode.SharedInbox,
        };

    private IDisposable Bind(
        string subject,
        string? queueGroup,
        Func<NatsMsg<byte[]>, CancellationToken, Task> consume)
    {
        var cts = new CancellationTokenSource();
        var sub = Subscribe(subject, queueGroup, cts.Token).GetAwaiter().GetResult();
        var drain = Task.Run(() => Drain(sub, consume, cts.Token));
        var binding = new Binding(sub, cts, drain);
        lock (_bindings)
        {
            _bindings.Add(binding);
        }

        return binding;
    }

    private async Task<INatsSub<byte[]>> Subscribe(
        string subject,
        string? queueGroup,
        CancellationToken cancellationToken)
    {
        var connection = await Connection(cancellationToken);
        return await connection.SubscribeCoreAsync<byte[]>(
            subject,
            queueGroup,
            serializer: Bytes,
            cancellationToken: cancellationToken);
    }

    private async Task<NatsConnection> Connection(CancellationToken cancellationToken)
    {
        await Connect(cancellationToken);
        return _connection ?? throw new InvalidOperationException("NATS bus is not connected.");
    }

    private async Task Connect(CancellationToken cancellationToken)
    {
        if (_connection is not null)
        {
            return;
        }

        await _connect.WaitAsync(cancellationToken);
        try
        {
            if (_connection is not null)
            {
                return;
            }

            try
            {
                var connection = new NatsConnection(Options(_url, _retryOnInitialConnect));
                await connection.ConnectAsync();
                _connection = connection;
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                throw new InvalidOperationException($"KEBAB_BUS=nats could not reach {_url}.", error);
            }
        }
        finally
        {
            _connect.Release();
        }
    }

    private static async Task Drain(
        INatsSub<byte[]> sub,
        Func<NatsMsg<byte[]>, CancellationToken, Task> consume,
        CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var msg in sub.Msgs.ReadAllAsync(cancellationToken))
            {
                try
                {
                    await consume(msg, cancellationToken);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception)
                {
                    // Keep the subscription alive; consumers map handler errors.
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        finally
        {
            GC.KeepAlive(sub);
        }
    }

    /// <summary>
    /// Holds the NATS subscription strongly. The client only keeps a weak
    /// reference; dropping this lets GC unsubscribe and requests time out.
    /// </summary>
    private sealed class Binding(INatsSub<byte[]> sub, CancellationTokenSource cts, Task drain) : IDisposable
    {
        private int _done;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _done, 1) != 0)
            {
                return;
            }

            cts.Cancel();
            drain.ContinueWith(_ => sub.DisposeAsync().AsTask(), TaskScheduler.Default);
        }
    }
}

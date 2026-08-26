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
            var reply = await handler(msg.Data ?? [], cancellationToken);
            if (!string.IsNullOrEmpty(msg.ReplyTo))
            {
                await msg.ReplyAsync(reply.ToArray(), cancellationToken: cancellationToken);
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
        var reply = await connection.RequestAsync<byte[], byte[]>(
            subject,
            payload.ToArray(),
            cancellationToken: cancellationToken);
        return reply.Data ?? [];
    }

    public async Task Publish(
        string subject,
        ReadOnlyMemory<byte> payload,
        CancellationToken cancellationToken = default)
    {
        var connection = await Connection(cancellationToken);
        await connection.PublishAsync(subject, payload.ToArray(), cancellationToken: cancellationToken);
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

    private IDisposable Bind(
        string subject,
        string? queueGroup,
        Func<NatsMsg<byte[]>, CancellationToken, Task> consume)
    {
        var cts = new CancellationTokenSource();
        var sub = Subscribe(subject, queueGroup, cts.Token).GetAwaiter().GetResult();
        var drain = Task.Run(() => Drain(sub, consume, cts.Token), cts.Token);
        var binding = new Unsubscriber(() =>
        {
            cts.Cancel();
            drain.ContinueWith(_ => sub.DisposeAsync().AsTask(), TaskScheduler.Default);
        });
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
                var opts = NatsOpts.Default with
                {
                    Url = _url,
                    Name = "kebab",
                    ConnectTimeout = TimeSpan.FromSeconds(_retryOnInitialConnect ? 10 : 2),
                    RequestTimeout = TimeSpan.FromSeconds(30),
                    RetryOnInitialConnect = _retryOnInitialConnect,
                };
                var connection = new NatsConnection(opts);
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

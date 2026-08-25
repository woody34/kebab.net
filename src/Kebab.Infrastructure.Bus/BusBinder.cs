using System.Text.Json;
using Kebab.Domain;

namespace Kebab.Infrastructure.Bus;

internal static class BusBinder
{
    public static IDisposable Reply<TRequest, TResponse>(
        IMessageBus bus,
        string subject,
        Func<TRequest, CancellationToken, Task<Result<TResponse, PortError>>> handle) =>
        bus.Reply(subject, async (payload, cancellationToken) =>
        {
            BusRequest request;
            try
            {
                request = BusJson.Deserialize<BusRequest>(payload.Span);
            }
            catch (Exception error)
            {
                return BusReply.Fail("unknown", new PortError.Backend(error.Message));
            }

            try
            {
                var incoming = request.Payload.Deserialize<TRequest>(BusJson.Options)
                    ?? throw new InvalidOperationException($"Request payload missing for {subject}.");
                var result = await handle(incoming, cancellationToken);
                return result.IsOk
                    ? BusReply.OkBody(request.RequestId, result.Value)
                    : BusReply.Fail(request.RequestId, result.Error!);
            }
            catch (Exception error)
            {
                return BusReply.Fail(request.RequestId, new PortError.Backend(error.Message));
            }
        });

    public static IDisposable ReplyAuth<TRequest, TResponse>(
        IMessageBus bus,
        string subject,
        Func<TRequest, CancellationToken, Task<Result<TResponse, AuthError>>> handle) =>
        bus.Reply(subject, async (payload, cancellationToken) =>
        {
            BusRequest request;
            try
            {
                request = BusJson.Deserialize<BusRequest>(payload.Span);
            }
            catch (Exception error)
            {
                return BusReply.FailAuth("unknown", new AuthError.InvalidToken(error.Message));
            }

            try
            {
                var incoming = request.Payload.Deserialize<TRequest>(BusJson.Options)
                    ?? throw new InvalidOperationException($"Request payload missing for {subject}.");
                var result = await handle(incoming, cancellationToken);
                return result.IsOk
                    ? BusReply.OkBody(request.RequestId, result.Value)
                    : BusReply.FailAuth(request.RequestId, result.Error!);
            }
            catch (Exception error)
            {
                return BusReply.FailAuth(request.RequestId, new AuthError.InvalidToken(error.Message));
            }
        });
}

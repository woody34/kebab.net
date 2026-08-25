using System.Text.Json;
using Kebab.Domain;

namespace Kebab.Infrastructure.Bus;

internal sealed class BusClient(IMessageBus bus)
{
    public async Task<Result<T, PortError>> Ask<T>(
        string subject,
        object payload,
        CancellationToken cancellationToken = default)
    {
        var requestId = Guid.NewGuid().ToString("N");
        var bytes = BusJson.Serialize(new BusRequest(requestId, BusJson.Element(payload)));
        ReadOnlyMemory<byte> replyBytes;
        try
        {
            replyBytes = await bus.Request(subject, bytes, cancellationToken);
        }
        catch (Exception error)
        {
            return Result<T, PortError>.Err(new PortError.Backend(error.Message));
        }

        BusReply reply;
        try
        {
            reply = BusJson.Deserialize<BusReply>(replyBytes.Span);
        }
        catch (Exception error)
        {
            return Result<T, PortError>.Err(new PortError.Backend(error.Message));
        }

        if (!reply.Ok)
        {
            return Result<T, PortError>.Err(
                (reply.Error ?? new BusError("backend", "Bus reply failed.")).ToPortError());
        }

        if (reply.Body is null
            || reply.Body.Value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            return Result<T, PortError>.Ok(default!);
        }

        var body = reply.Body.Value.Deserialize<T>(BusJson.Options);
        return Result<T, PortError>.Ok(body!);
    }

    public async Task<Result<Session, AuthError>> AskSession(
        string subject,
        object payload,
        CancellationToken cancellationToken = default)
    {
        var requestId = Guid.NewGuid().ToString("N");
        var bytes = BusJson.Serialize(new BusRequest(requestId, BusJson.Element(payload)));
        ReadOnlyMemory<byte> replyBytes;
        try
        {
            replyBytes = await bus.Request(subject, bytes, cancellationToken);
        }
        catch (Exception error)
        {
            return Result<Session, AuthError>.Err(new AuthError.InvalidToken(error.Message));
        }

        BusReply reply;
        try
        {
            reply = BusJson.Deserialize<BusReply>(replyBytes.Span);
        }
        catch (Exception error)
        {
            return Result<Session, AuthError>.Err(new AuthError.InvalidToken(error.Message));
        }

        if (!reply.Ok)
        {
            return Result<Session, AuthError>.Err(
                (reply.Error ?? new BusError("invalid_token", "Auth reply failed.")).ToAuthError());
        }

        if (reply.Body is null
            || reply.Body.Value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            return Result<Session, AuthError>.Err(new AuthError.InvalidToken("Auth reply had no session"));
        }

        var wire = reply.Body.Value.Deserialize<SessionWire>(BusJson.Options);
        if (wire is null)
        {
            return Result<Session, AuthError>.Err(new AuthError.InvalidToken("Auth reply had no session"));
        }

        return Result<Session, AuthError>.Ok(wire.ToSession());
    }
}

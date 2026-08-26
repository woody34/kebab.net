namespace Kebab.Domain;

public abstract record AuthError(string Message)
{
    public sealed record MissingToken() : AuthError("No session token on the request");

    public sealed record InvalidToken(string Detail) : AuthError(Detail);

    public sealed record Unavailable(string Detail) : AuthError(Detail);
}

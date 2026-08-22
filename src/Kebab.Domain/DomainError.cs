namespace Kebab.Domain;

public abstract record DomainError(string Message)
{
    public sealed record RevisionNotFound(string RevisionId)
        : DomainError($"Revision {RevisionId} not found on article");

    public sealed record DuplicateRevision(string RevisionId)
        : DomainError($"Revision {RevisionId} already exists on article");

    public sealed record IllegalTransition(ArticleStatus From, ArticleStatus To, string RevisionId)
        : DomainError($"Transition from {From.Label()} to {To.Label()} is not allowed for revision {RevisionId}");

    public sealed record NotPermitted(string Roles, string RevisionId, ArticleStatus To)
        : DomainError($"Roles [{Roles}] may not transition revision {RevisionId} to {To.Label()}");
}

public abstract record PortError(string Message)
{
    public sealed record SlugConflict(string Slug)
        : PortError($"An article with slug \"{Slug}\" already exists");

    public sealed record SequenceConflict(string AggregateId, ulong Expected, ulong Actual)
        : PortError($"Aggregate \"{AggregateId}\" is at sequence {Actual}, not the expected {Expected}");

    public sealed record Backend(string Detail) : PortError(Detail);
}

public abstract record AuthError(string Message)
{
    public sealed record MissingToken() : AuthError("No session token on the request");

    public sealed record InvalidToken(string Detail) : AuthError(Detail);
}

public readonly struct Result<T, TError>
{
    public bool IsOk { get; }
    public T? Value { get; }
    public TError? Error { get; }

    private Result(bool isOk, T? value, TError? error)
    {
        IsOk = isOk;
        Value = value;
        Error = error;
    }

    public static Result<T, TError> Ok(T value) => new(true, value, default);

    public static Result<T, TError> Err(TError error) => new(false, default, error);

    public Result<TNext, TError> Map<TNext>(Func<T, TNext> map) =>
        IsOk ? Result<TNext, TError>.Ok(map(Value!)) : Result<TNext, TError>.Err(Error!);
}

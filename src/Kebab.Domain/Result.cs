namespace Kebab.Domain;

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

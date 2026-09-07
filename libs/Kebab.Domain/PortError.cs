namespace Kebab.Domain;

public abstract record PortError(string Message)
{
    public sealed record SlugConflict(string Slug)
        : PortError($"An article with slug \"{Slug}\" already exists");

    public sealed record SequenceConflict(string AggregateId, ulong Expected, ulong Actual)
        : PortError($"Aggregate \"{AggregateId}\" is at sequence {Actual}, not the expected {Expected}");

    public sealed record Backend(string Detail) : PortError(Detail);
}

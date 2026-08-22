namespace Kebab.Domain;

public enum UnhelpfulReason
{
    OutOfDate,
    MissingSteps,
    Confusing,
    SomethingElse,
}

public static class UnhelpfulReasons
{
    public static string Label(this UnhelpfulReason reason) =>
        reason switch
        {
            UnhelpfulReason.OutOfDate => "out_of_date",
            UnhelpfulReason.MissingSteps => "missing_steps",
            UnhelpfulReason.Confusing => "confusing",
            UnhelpfulReason.SomethingElse => "something_else",
            _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, null),
        };
}

public sealed record HelpfulnessVote(
    string Id,
    string Slug,
    string ArticleId,
    string RevisionId,
    bool Helpful,
    UnhelpfulReason? Reason,
    string Uid,
    string? Name,
    string CreatedAt);

public interface IHelpfulnessRepository
{
    Task<Result<HelpfulnessVote, PortError>> Record(HelpfulnessVote vote);
    Task<Result<IReadOnlyList<HelpfulnessVote>, PortError>> ListForArticle(string slug);
}

public enum DistributionKind
{
    Print,
    Packet,
}

public static class DistributionKinds
{
    public static string Label(this DistributionKind kind) =>
        kind switch
        {
            DistributionKind.Print => "print",
            DistributionKind.Packet => "packet",
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
        };
}

public sealed record PrintAudit(
    string Id,
    string ArticleId,
    string RevisionId,
    DistributionKind Kind,
    string Uid,
    string? Name,
    string PrintedAt);

public interface IPrintAuditRepository
{
    Task<Result<PrintAudit, PortError>> Record(PrintAudit entry);
    Task<Result<IReadOnlyList<PrintAudit>, PortError>> ListForArticle(string articleId);
}

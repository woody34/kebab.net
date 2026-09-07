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

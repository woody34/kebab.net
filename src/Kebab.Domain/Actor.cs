namespace Kebab.Domain;

/// <summary>
/// The acting user for an audited operation. Every write is attributed from a verified session.
/// </summary>
public sealed record Actor(string Uid, string? Name, IReadOnlyList<Role> Roles)
{
    public bool MayDrive(ArticleStatus to) => Roles.Any(role => role.MayDrive(to));

    public string RoleLabels() => string.Join(", ", Roles.Select(role => role.Label()));
}

/// <summary>
/// A verified caller. Identity is never taken from a request body.
/// </summary>
public sealed record Session(string Uid, string? Name, IReadOnlyList<Role> Roles, string? Email = null)
{
    public Actor ToActor() => new(Uid, Name, Roles);

    public bool HasKbAccess() => Roles.Count > 0;

    /// <summary>
    /// Derived from the write gate on driving a revision to Approved, so the
    /// review-surface read gate cannot drift from the approve transition.
    /// </summary>
    public bool MayReview() => ToActor().MayDrive(ArticleStatus.Approved);

    public bool MayControl() => Roles.Contains(Role.Root);
}


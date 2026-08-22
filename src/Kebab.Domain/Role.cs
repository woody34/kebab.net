namespace Kebab.Domain;

public enum Role
{
    Reader,
    Reviewer,
    Admin,
}

public static class Roles
{
    public static IReadOnlyList<Role> ForTransition(ArticleStatus to) =>
        to switch
        {
            ArticleStatus.InReview or ArticleStatus.Approved or ArticleStatus.Rejected =>
                [Role.Reviewer, Role.Admin],
            ArticleStatus.Published or ArticleStatus.Archived or ArticleStatus.Superseded =>
                [Role.Admin],
            _ => throw new ArgumentOutOfRangeException(nameof(to), to, null),
        };

    public static bool MayDrive(this Role role, ArticleStatus to) =>
        ForTransition(to).Contains(role);

    public static string Label(this Role role) =>
        role switch
        {
            Role.Reader => "Reader",
            Role.Reviewer => "Reviewer",
            Role.Admin => "Admin",
            _ => throw new ArgumentOutOfRangeException(nameof(role), role, null),
        };

    public static Role? Named(string name)
    {
        foreach (var role in new[] { Role.Reader, Role.Reviewer, Role.Admin })
        {
            if (role.Label().Equals(name.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return role;
            }
        }

        return null;
    }
}

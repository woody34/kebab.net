using Kebab.Domain;
using Kebab.Infrastructure.Auth;

namespace Kebab.Api;

/// <summary>
/// Who may fetch a stored object.
///
/// The route used to check only that the key was path-safe and the object
/// existed, so anyone holding a URL got the bytes: draft screenshots written
/// during ingest, media of archived articles, and anything shared before
/// access was taken away. An unguessable key makes discovery hard and is not
/// authorization, because it cannot be revoked.
///
/// The old comment said authentication was impossible here because an
/// <c>&lt;img&gt;</c> cannot send a bearer header. True of the header, and
/// false of the cookie: a same-origin image request carries <c>kebab.sid</c>
/// like every other request the page makes.
/// </summary>
internal static class MediaAccess
{
    /// <summary>
    /// The one prefix the signed-out login page needs. Tenant branding is
    /// shown before anyone has signed in, so it cannot be behind a session;
    /// it is also chosen by an operator rather than written by ingest.
    /// </summary>
    private const string PublicBranding = "branding/";

    public static bool IsPublic(string key) =>
        key.StartsWith(PublicBranding, StringComparison.Ordinal);

    /// <summary>
    /// May this caller have the object? Public branding is always yes.
    /// Everything else needs a session, and article media additionally needs
    /// the owning revision to be one this caller may read.
    /// </summary>
    public static async Task<bool> Allowed(
        string key,
        HttpContext context,
        CookieSessions cookies,
        IAuthVerifier auth,
        IArticleRepository articles)
    {
        if (IsPublic(key))
        {
            return true;
        }

        var session = await Caller(context, cookies, auth);
        if (session is null || !session.HasKbAccess())
        {
            return false;
        }

        // profiles/{uid}/photo: a signed-in reader may see a byline photo, and
        // there is no revision behind it to consult.
        var segments = key.Split('/');
        if (segments.Length < 3 || segments[0] == "profiles")
        {
            return true;
        }

        return await MayReadRevision(segments[0], segments[1], session, articles);
    }

    /// <summary>
    /// Media follows its article. A published revision is readable by anyone
    /// signed in; anything still in review, rejected, superseded or archived
    /// is for the people who can see the article in that state.
    /// </summary>
    private static async Task<bool> MayReadRevision(
        string slug,
        string revisionId,
        Session session,
        IArticleRepository articles)
    {
        var found = await articles.FindBySlug(slug);
        if (!found.IsOk)
        {
            // The store could not answer. Refusing is the safe direction.
            return false;
        }

        if (found.Value is not { } article)
        {
            // No article owns this key. Nothing to authorize it against, and
            // it is not a shape ingest produces.
            return false;
        }

        var revision = article.Revision(revisionId);
        if (revision is null)
        {
            return false;
        }

        return revision.Status == ArticleStatus.Published
            ? article.PublishedRevisionId == revisionId
            : session.MayReview();
    }

    private static async Task<Session?> Caller(
        HttpContext context,
        CookieSessions cookies,
        IAuthVerifier auth)
    {
        var header = MachineTokens.Presented(context.Request.Headers.Authorization.ToString());
        if (!string.IsNullOrEmpty(header))
        {
            var verified = await auth.Verify(header);
            return verified.IsOk ? verified.Value : null;
        }

        if (context.Request.Cookies.TryGetValue(SessionTickets.CookieName, out var ticket)
            && !string.IsNullOrEmpty(ticket))
        {
            var resolved = await cookies.Resolve(ticket);
            return resolved.IsOk ? resolved.Value : null;
        }

        return null;
    }
}

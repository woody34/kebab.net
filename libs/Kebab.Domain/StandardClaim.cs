namespace Kebab.Domain;

public enum StandardClaim
{
    Supports,
    Enables,
    ProvidesEvidenceFor,
}

public static class StandardClaims
{
    public static string Wire(this StandardClaim claim) =>
        claim switch
        {
            StandardClaim.Supports => "supports",
            StandardClaim.Enables => "enables",
            StandardClaim.ProvidesEvidenceFor => "provides-evidence-for",
            _ => throw new ArgumentOutOfRangeException(nameof(claim), claim, null),
        };
}

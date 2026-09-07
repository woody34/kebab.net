namespace Kebab.Domain;

public interface IVerificationRepository
{
    Task<Result<VerificationEntry, PortError>> Record(VerificationEntry entry);
    Task<Result<VerificationEntry?, PortError>> FindBySlug(string slug);

    /// <summary>Batched lookup for list surfaces: one round trip, keyed by slug.</summary>
    Task<Result<IReadOnlyDictionary<string, VerificationEntry>, PortError>> FindBySlugs(
        IReadOnlyCollection<string> slugs);
}

using Kebab.Domain;

namespace Kebab.Infrastructure.Memory;

public sealed class InMemoryAppearanceRepository : IAppearanceRepository
{
    private readonly object _gate = new();
    private SiteAppearance _current = SiteAppearance.Empty;

    public Task<Result<SiteAppearance, PortError>> Load()
    {
        lock (_gate)
        {
            return Task.FromResult(Result<SiteAppearance, PortError>.Ok(Clone(_current)));
        }
    }

    public Task<Result<SiteAppearance, PortError>> Save(SiteAppearance appearance)
    {
        lock (_gate)
        {
            _current = Clone(appearance);
            return Task.FromResult(Result<SiteAppearance, PortError>.Ok(Clone(_current)));
        }
    }

    private static SiteAppearance Clone(SiteAppearance source) =>
        System.Text.Json.JsonSerializer.Deserialize<SiteAppearance>(
            System.Text.Json.JsonSerializer.Serialize(source)) ?? SiteAppearance.Empty;
}

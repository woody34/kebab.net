namespace Kebab.Domain;

public interface IAssetStore
{
    Task<Result<string, PortError>> Put(string key, byte[] bytes, CancellationToken cancellationToken = default);
    Task<Result<byte[]?, PortError>> Get(string key, CancellationToken cancellationToken = default);
    string UrlFor(string key);
}

namespace Kebab.Domain;

public interface IAssetStore
{
    Task<Result<string, PortError>> Put(string key, byte[] bytes);
    Task<Result<byte[]?, PortError>> Get(string key);
    string UrlFor(string key);
}

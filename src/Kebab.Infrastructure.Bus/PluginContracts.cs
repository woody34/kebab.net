namespace Kebab.Infrastructure.Bus;

/// <summary>
/// Identity of the auth consumer the API is talking to. Cookie issuance stays
/// on the host; the consumer answers <c>kebab.auth.*</c>.
/// </summary>
public interface IAuthPlugin
{
    string Id { get; }
}


namespace Kebab.Domain;

public sealed record DemoLogin(string Email, string Password, string Name, IReadOnlyList<string> Roles);

public interface ICredentialLogin
{
    Task<Result<Session, AuthError>> SignIn(string identifier, string password);

    IReadOnlyList<DemoLogin> DemoLogins();
}

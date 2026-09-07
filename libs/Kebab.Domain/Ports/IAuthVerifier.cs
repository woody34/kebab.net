namespace Kebab.Domain;

public interface IAuthVerifier
{
    Task<Result<Session, AuthError>> Verify(string bearer);
}

using PayFlow.Application.Auth;

namespace PayFlow.Application.Abstractions;

/// <summary>Creates signed access tokens. Implemented in Infrastructure.</summary>
public interface ITokenService
{
    AccessToken CreateAccessToken(AuthUser user);
}
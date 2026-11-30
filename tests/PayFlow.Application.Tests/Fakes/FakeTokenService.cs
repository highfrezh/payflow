using PayFlow.Application.Abstractions;
using PayFlow.Application.Auth;

namespace PayFlow.Application.Tests.Fakes;

internal sealed class FakeTokenService : ITokenService
{
    public static readonly DateTimeOffset Expiry = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

    public AccessToken CreateAccessToken(AuthUser user) => new($"token-for-{user.Id}", Expiry);
}
using PayFlow.Application.Abstractions;
using PayFlow.Application.Auth;
using PayFlow.Application.Common;

namespace PayFlow.Application.Tests.Fakes;

internal sealed class FakeIdentityService : IIdentityService
{
    private readonly Dictionary<string, (AuthUser User, string Password)> _accounts = new(StringComparer.OrdinalIgnoreCase);

    public Task<AuthUser> RegisterAsync(string email, string password, CancellationToken cancellationToken)
    {
        if (_accounts.ContainsKey(email))
        {
            throw new ConflictException("An account with this email already exists.");
        }

        var user = new AuthUser(Guid.NewGuid(), email, Array.Empty<string>());
        _accounts[email] = (user, password);
        return Task.FromResult(user);
    }

    public Task<AuthUser?> ValidateCredentialsAsync(string email, string password, CancellationToken cancellationToken)
    {
        var found = _accounts.TryGetValue(email, out var account) && account.Password == password ? account.User : null;
        return Task.FromResult<AuthUser?>(found);
    }
}
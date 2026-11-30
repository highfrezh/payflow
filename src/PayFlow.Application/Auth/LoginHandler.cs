using PayFlow.Application.Abstractions;
using PayFlow.Application.Common;

namespace PayFlow.Application.Auth;

public sealed record LoginCommand(string Email, string Password);

public sealed record LoginResult(string AccessToken, DateTimeOffset ExpiresAt);

/// <summary>The "sign in" use case: check the password, then hand out a short-lived access token.</summary>
public sealed class LoginHandler(IIdentityService identity, ITokenService tokens)
{
    public async Task<LoginResult> HandleAsync(LoginCommand command, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(command.Email) || string.IsNullOrEmpty(command.Password))
        {
            throw InvalidLogin();
        }

        var user = await identity.ValidateCredentialsAsync(command.Email.Trim(), command.Password, cancellationToken)
            ?? throw InvalidLogin();

        var token = tokens.CreateAccessToken(user);

        return new LoginResult(token.Value, token.ExpiresAt);
    }

    // The SAME message for every failure (unknown email, wrong password, locked account),
    // so an attacker cannot learn which accounts exist.
    private static AuthenticationFailedException InvalidLogin() => new("Invalid email or password.");
}
using PayFlow.Application.Abstractions;
using PayFlow.Application.Common;

namespace PayFlow.Application.Auth;

public sealed record RegisterUserCommand(string Email, string Password);

/// <summary>The "create an account" use case.</summary>
public sealed class RegisterUserHandler(IIdentityService identity)
{
    private const int MaxEmailLength = 256;

    public async Task<AuthUser> HandleAsync(RegisterUserCommand command, CancellationToken cancellationToken = default)
    {
        var email = command.Email?.Trim();

        if (string.IsNullOrEmpty(email) || email.Length > MaxEmailLength)
        {
            throw new InvalidRequestException($"An email is required (at most {MaxEmailLength} characters).");
        }

        if (string.IsNullOrEmpty(command.Password))
        {
            throw new InvalidRequestException("A password is required.");
        }

        return await identity.RegisterAsync(email, command.Password, cancellationToken);
    }
}
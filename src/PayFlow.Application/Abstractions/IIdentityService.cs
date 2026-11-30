using PayFlow.Application.Auth;

namespace PayFlow.Application.Abstractions;

/// <summary>Creates accounts and checks passwords. Implemented in Infrastructure with ASP.NET Core Identity.</summary>
public interface IIdentityService
{
    /// <summary>Creates an account. Throws ConflictException if the email is taken, InvalidRequestException if the password is too weak.</summary>
    Task<AuthUser> RegisterAsync(string email, string password, CancellationToken cancellationToken);

    /// <summary>Returns the user if the email and password are correct, otherwise null. Repeated failures lock the account for a while.</summary>
    Task<AuthUser?> ValidateCredentialsAsync(string email, string password, CancellationToken cancellationToken);
}
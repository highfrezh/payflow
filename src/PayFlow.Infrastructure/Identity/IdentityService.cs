using Microsoft.AspNetCore.Identity;
using PayFlow.Application.Abstractions;
using PayFlow.Application.Auth;
using PayFlow.Application.Common;

namespace PayFlow.Infrastructure.Identity;

public sealed class IdentityService(UserManager<ApplicationUser> userManager, IIdGenerator ids) : IIdentityService
{
    public async Task<AuthUser> RegisterAsync(string email, string password, CancellationToken cancellationToken)
    {
        // The email is also the user name. Identity hashes the password (PBKDF2 with a random salt)
        // and only ever stores the hash, never the password itself.
        var user = new ApplicationUser { Id = ids.NewId(), UserName = email, Email = email };

        var result = await userManager.CreateAsync(user, password);

        if (!result.Succeeded)
        {
            if (result.Errors.Any(error => error.Code is nameof(IdentityErrorDescriber.DuplicateEmail)
                                                       or nameof(IdentityErrorDescriber.DuplicateUserName)))
            {
                throw new ConflictException("An account with this email already exists.");
            }

            // Identity's messages are written for users, for example "Passwords must have at least one digit".
            throw new InvalidRequestException(string.Join(" ", result.Errors.Select(error => error.Description)));
        }

        return new AuthUser(user.Id, email, Array.Empty<string>());
    }

    public async Task<AuthUser?> ValidateCredentialsAsync(string email, string password, CancellationToken cancellationToken)
    {
        var user = await userManager.FindByEmailAsync(email);

        if (user is null || await userManager.IsLockedOutAsync(user))
        {
            return null;
        }

        if (!await userManager.CheckPasswordAsync(user, password))
        {
            await userManager.AccessFailedAsync(user); // after 5 failures the account is locked for 5 minutes
            return null;
        }

        await userManager.ResetAccessFailedCountAsync(user);
        var roles = await userManager.GetRolesAsync(user);

        return new AuthUser(user.Id, user.Email ?? email, roles.ToList());
    }
}
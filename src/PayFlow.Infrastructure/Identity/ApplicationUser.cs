using Microsoft.AspNetCore.Identity;

namespace PayFlow.Infrastructure.Identity;

/// <summary>
/// The login account (table AspNetUsers). It lives in Infrastructure on purpose: the Domain only knows a
/// user id, never ASP.NET Core Identity.
/// </summary>
public sealed class ApplicationUser : IdentityUser<Guid>
{
}
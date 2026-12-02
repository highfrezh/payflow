using System.ComponentModel.DataAnnotations;

namespace PayFlow.Api.Contracts;

// These records are the JSON that goes in and out of the API. They are separate from the Application's
// types so the public shape of the API can be changed without touching the business code.

public sealed record RegisterRequest(
    [param: Required, EmailAddress, StringLength(256)] string Email,
    [param: Required, StringLength(128, MinimumLength = 8)] string Password);

public sealed record RegisterResponse(Guid UserId, string Email);

public sealed record LoginRequest(
    [param: Required, EmailAddress] string Email,
    [param: Required] string Password);

public sealed record LoginResponse(string AccessToken, string TokenType, DateTimeOffset ExpiresAt);

public sealed record MeResponse(string? UserId, string? Email, IReadOnlyList<string> Roles);

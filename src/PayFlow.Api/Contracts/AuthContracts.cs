namespace PayFlow.Api.Contracts;

// These records are the JSON that goes in and out of the API. They are separate from the Application's
// types so the public shape of the API can be changed without touching the business code.

public sealed record RegisterRequest(string Email, string Password);

public sealed record RegisterResponse(Guid UserId, string Email);

public sealed record LoginRequest(string Email, string Password);

public sealed record LoginResponse(string AccessToken, string TokenType, DateTimeOffset ExpiresAt);

public sealed record MeResponse(string? UserId, string? Email, IReadOnlyList<string> Roles);
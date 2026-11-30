namespace PayFlow.Application.Auth;

/// <summary>The few facts about a signed-in person that the rest of the application needs.</summary>
public sealed record AuthUser(Guid Id, string Email, IReadOnlyList<string> Roles);

/// <summary>A signed access token and the moment it stops being valid.</summary>
public sealed record AccessToken(string Value, DateTimeOffset ExpiresAt);
namespace PayFlow.Infrastructure.Authentication;

/// <summary>Settings for the access tokens. The signing key must come from user-secrets or an environment variable, never from a committed file.</summary>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; init; } = "PayFlow";

    public string Audience { get; init; } = "PayFlow.Api";

    /// <summary>The secret used to sign tokens. At least 32 characters. Anyone who knows it can forge tokens.</summary>
    public string SigningKey { get; init; } = string.Empty;

    /// <summary>Short on purpose: a stolen token stops working soon.</summary>
    public int AccessTokenMinutes { get; init; } = 30;
}
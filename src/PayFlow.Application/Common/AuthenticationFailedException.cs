namespace PayFlow.Application.Common;

/// <summary>Authentication failed (e.g. invalid credentials or locked account). Mapped to HTTP 401.</summary>
public sealed class AuthenticationFailedException(string message) : Exception(message);
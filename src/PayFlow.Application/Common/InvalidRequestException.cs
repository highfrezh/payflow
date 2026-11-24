namespace PayFlow.Application.Common;

/// <summary>The request itself is not acceptable. The API will turn this into HTTP 400.</summary>
public sealed class InvalidRequestException(string message) : Exception(message);
namespace PayFlow.Application.Common;

/// <summary>The request clashes with something that already exists. The API will turn this into HTTP 409.</summary>
public sealed class ConflictException(string message) : Exception(message);
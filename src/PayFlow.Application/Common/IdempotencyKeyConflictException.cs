namespace PayFlow.Application.Common;

/// <summary>The same Idempotency-Key was used for a different request. The API will turn this into HTTP 409.</summary>
public sealed class IdempotencyKeyConflictException(string message) : Exception(message);
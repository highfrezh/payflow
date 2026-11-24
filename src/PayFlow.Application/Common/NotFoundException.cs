namespace PayFlow.Application.Common;

/// <summary>Something the request refers to does not exist. The API will turn this into HTTP 404.</summary>
public sealed class NotFoundException(string message) : Exception(message);
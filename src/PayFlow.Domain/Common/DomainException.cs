namespace PayFlow.Domain.Common;

/// <summary>Thrown when a business rule or invariant of the domain is violated.</summary>
public class DomainException(string message) : Exception(message);
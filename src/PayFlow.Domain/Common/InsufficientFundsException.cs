namespace PayFlow.Domain.Common;

/// <summary>Thrown when a wallet does not hold enough money for a debit.</summary>
public sealed class InsufficientFundsException(string message) : DomainException(message);
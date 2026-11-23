namespace PayFlow.Domain.Enums;

public enum TransferType
{
    /// <summary>Money moves from one user wallet to another.</summary>
    Transfer,

    /// <summary>Simulated deposit: money moves from the system funding wallet to a user wallet.</summary>
    Deposit
}
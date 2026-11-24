using PayFlow.Domain.Entities;

namespace PayFlow.Application.Abstractions;

/// <summary>How the application stores transfers (and, through them, ledger entries).</summary>
public interface ITransferRepository
{
    Task AddAsync(Transfer transfer, CancellationToken cancellationToken);
}
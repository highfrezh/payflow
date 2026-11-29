using PayFlow.Application.Abstractions;
using PayFlow.Domain.Entities;

namespace PayFlow.Infrastructure.Persistence.Repositories;

public sealed class TransferRepository(PayFlowDbContext db) : ITransferRepository
{
    public async Task AddAsync(Transfer transfer, CancellationToken cancellationToken)
    {
        // Adding the transfer also adds its two ledger entries. Nothing is written until the unit of work saves.
        await db.Transfers.AddAsync(transfer, cancellationToken);
    }
}
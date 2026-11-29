using System.Data;
using Microsoft.EntityFrameworkCore;
using PayFlow.Application.Abstractions;

namespace PayFlow.Infrastructure.Persistence;

public sealed class UnitOfWork(PayFlowDbContext db) : IUnitOfWork
{
    public async Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        // Read Committed plus explicit row locks (see WalletRepository) is enough for correct transfers.
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);

        try
        {
            var result = await work(cancellationToken);

            await db.SaveChangesAsync(cancellationToken);   // every change is written inside the transaction
            await transaction.CommitAsync(cancellationToken); // and becomes visible to others only now

            return result;
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            db.ChangeTracker.Clear(); // forget half-finished in-memory changes
            throw;
        }
    }
}
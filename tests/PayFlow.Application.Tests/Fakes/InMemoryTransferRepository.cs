using PayFlow.Application.Abstractions;
using PayFlow.Domain.Entities;

namespace PayFlow.Application.Tests.Fakes;

internal sealed class InMemoryTransferRepository : ITransferRepository
{
    public List<Transfer> Saved { get; } = new();
    public IReadOnlyList<Transfer> All => Saved;

    public Task AddAsync(Transfer transfer, CancellationToken cancellationToken)
    {
        Saved.Add(transfer);
        return Task.CompletedTask;
    }
}
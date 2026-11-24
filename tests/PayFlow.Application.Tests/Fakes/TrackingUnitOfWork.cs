using PayFlow.Application.Abstractions;

namespace PayFlow.Application.Tests.Fakes;

/// <summary>Runs the work and records whether it would have been committed or rolled back.</summary>
internal sealed class TrackingUnitOfWork : IUnitOfWork
{
    public int Committed { get; private set; }
    public int RolledBack { get; private set; }

    public async Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        try
        {
            var result = await work(cancellationToken);
            Committed++;
            return result;
        }
        catch
        {
            RolledBack++;
            throw;
        }
    }
}
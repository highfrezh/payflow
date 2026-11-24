namespace PayFlow.Application.Abstractions;

/// <summary>Makes a group of changes all-or-nothing.</summary>
public interface IUnitOfWork
{
    /// <summary>
    /// Runs <paramref name="work"/> inside one database transaction. If it finishes, every change is
    /// saved and committed together. If it throws, everything is rolled back and the exception continues.
    /// </summary>
    Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken);
}
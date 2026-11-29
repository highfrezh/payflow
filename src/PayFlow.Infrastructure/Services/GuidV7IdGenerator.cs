using PayFlow.Application.Abstractions;

namespace PayFlow.Infrastructure.Services;

/// <summary>
/// Creates UUIDv7 ids: unique, and roughly sorted by creation time, which keeps database indexes efficient.
/// </summary>
public sealed class GuidV7IdGenerator : IIdGenerator
{
    public Guid NewId() => Guid.CreateVersion7();
}
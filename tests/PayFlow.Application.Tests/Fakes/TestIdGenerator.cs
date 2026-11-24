using PayFlow.Application.Abstractions;

namespace PayFlow.Application.Tests.Fakes;

internal sealed class TestIdGenerator : IIdGenerator
{
    public Guid NewId() => Guid.NewGuid();
}
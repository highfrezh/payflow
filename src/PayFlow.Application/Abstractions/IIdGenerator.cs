namespace PayFlow.Application.Abstractions;

/// <summary>Creates new ids for entities. Implemented in Infrastructure.</summary>
public interface IIdGenerator
{
    Guid NewId();
}
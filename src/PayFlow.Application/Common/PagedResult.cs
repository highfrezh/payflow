namespace PayFlow.Application.Common;

/// <summary>Generic wrapper for paged query results.</summary>
public sealed record PagedResult<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages);

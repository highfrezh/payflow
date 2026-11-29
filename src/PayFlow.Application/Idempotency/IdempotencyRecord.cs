namespace PayFlow.Application.Idempotency;

/// <summary>
/// Remembers the outcome of one request, so a retry with the same key can be answered without repeating the work.
/// A key belongs to one user: two users may use the same key text without clashing.
/// </summary>
public sealed class IdempotencyRecord
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }

    /// <summary>The value of the client's Idempotency-Key header.</summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>A fingerprint of the request, used to detect the same key being reused for a different request.</summary>
    public string RequestHash { get; set; } = string.Empty;

    public Guid? TransferId { get; set; }

    /// <summary>The original result, saved as JSON so it can be returned again.</summary>
    public string? ResponseBody { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
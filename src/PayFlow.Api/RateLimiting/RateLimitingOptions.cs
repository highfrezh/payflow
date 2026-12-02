namespace PayFlow.Api.RateLimiting;

public enum RateLimitAlgorithm
{
    SlidingWindow,
    FixedWindow
}

public sealed class RateLimitingOptions
{
    public const string SectionName = "RateLimiting";

    public bool Enabled { get; init; } = true;
    public RateLimitAlgorithm Algorithm { get; init; } = RateLimitAlgorithm.SlidingWindow;
    public int PermitLimit { get; init; } = 100;
    public int WindowSeconds { get; init; } = 60;

    /// <summary>Optional prefix to isolate keys per test or environment.</summary>
    public string KeyPrefix { get; init; } = "payflow";
}

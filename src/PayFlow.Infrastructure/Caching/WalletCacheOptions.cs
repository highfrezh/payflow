namespace PayFlow.Infrastructure.Caching;

public sealed class WalletCacheOptions
{
    public const string SectionName = "WalletCache";

    public bool Enabled { get; init; } = true;
    public int TtlSeconds { get; init; } = 30;
    public string KeyPrefix { get; init; } = "payflow";
}

using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PayFlow.Application.Abstractions;
using PayFlow.Application.Wallets;
using StackExchange.Redis;

namespace PayFlow.Infrastructure.Caching;

/// <summary>
/// Redis-backed cache-aside store for wallet balances.
/// Fails gracefully if Redis is unavailable so PostgreSQL reads always continue working.
/// </summary>
public sealed class RedisWalletBalanceCache(
    IConnectionMultiplexer redis,
    IOptionsMonitor<WalletCacheOptions> optionsMonitor,
    ILogger<RedisWalletBalanceCache> logger) : IWalletBalanceCache
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<WalletBalanceResult?> GetAsync(Guid userId, CancellationToken cancellationToken)
    {
        var opts = optionsMonitor.CurrentValue;
        if (!opts.Enabled || !redis.IsConnected)
        {
            return null;
        }

        try
        {
            var value = await redis.GetDatabase().StringGetAsync(BuildKey(opts.KeyPrefix, userId));
            if (value.IsNullOrEmpty)
            {
                return null;
            }

            return JsonSerializer.Deserialize<WalletBalanceResult>(value.ToString(), JsonOptions);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to read wallet balance cache for user {UserId}.", userId);
            return null;
        }
    }

    public async Task SetAsync(WalletBalanceResult balance, CancellationToken cancellationToken)
    {
        var opts = optionsMonitor.CurrentValue;
        if (!opts.Enabled || !redis.IsConnected || opts.TtlSeconds <= 0)
        {
            return;
        }

        try
        {
            var payload = JsonSerializer.Serialize(balance with { FromCache = false }, JsonOptions);
            await redis.GetDatabase().StringSetAsync(
                BuildKey(opts.KeyPrefix, balance.UserId),
                payload,
                TimeSpan.FromSeconds(opts.TtlSeconds));
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to write wallet balance cache for user {UserId}.", balance.UserId);
        }
    }

    public async Task InvalidateAsync(Guid userId, CancellationToken cancellationToken)
    {
        var opts = optionsMonitor.CurrentValue;
        if (!opts.Enabled || !redis.IsConnected)
        {
            return;
        }

        try
        {
            await redis.GetDatabase().KeyDeleteAsync(BuildKey(opts.KeyPrefix, userId));
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to invalidate wallet balance cache for user {UserId}.", userId);
        }
    }

    private static string BuildKey(string prefix, Guid userId) => $"{prefix}:wallet:balance:{userId:N}";
}

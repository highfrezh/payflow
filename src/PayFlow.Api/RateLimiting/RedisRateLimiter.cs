using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace PayFlow.Api.RateLimiting;

public sealed record RateLimitDecision(bool Allowed, int Limit, int Remaining, int RetryAfterSeconds);

/// <summary>
/// Distributed rate limiter backed by atomic Redis Lua scripts.
/// Supports both Sliding Window (ZSET) and Fixed Window (INCR+EXPIRE) algorithms,
/// and fails open if Redis is temporarily unreachable.
/// </summary>
public sealed class RedisRateLimiter(
    IConnectionMultiplexer redis,
    IOptionsMonitor<RateLimitingOptions> optionsMonitor,
    TimeProvider clock,
    ILogger<RedisRateLimiter> logger)
{
    private const string SlidingWindowLua = """
        local now = tonumber(ARGV[1])
        local windowMs = tonumber(ARGV[2])
        local limit = tonumber(ARGV[3])
        local member = ARGV[4]

        redis.call('ZREMRANGEBYSCORE', KEYS[1], 0, now - windowMs)
        local count = redis.call('ZCARD', KEYS[1])
        if count < limit then
            redis.call('ZADD', KEYS[1], now, member)
            redis.call('PEXPIRE', KEYS[1], windowMs)
            return { 1, limit - count - 1, 0 }
        else
            local oldest = redis.call('ZRANGE', KEYS[1], 0, 0, 'WITHSCORES')
            local retryMs = windowMs
            if #oldest >= 2 then
                retryMs = math.max(1000, windowMs - (now - tonumber(oldest[2])))
            end
            return { 0, 0, math.ceil(retryMs / 1000) }
        end
        """;

    private const string FixedWindowLua = """
        local current = redis.call('INCR', KEYS[1])
        if current == 1 then
            redis.call('EXPIRE', KEYS[1], tonumber(ARGV[2]))
        end
        local ttl = redis.call('TTL', KEYS[1])
        if ttl < 0 then
            ttl = tonumber(ARGV[2])
        end
        return { current, ttl }
        """;

    public async Task<RateLimitDecision> CheckAsync(string clientKey, CancellationToken cancellationToken)
    {
        var opts = optionsMonitor.CurrentValue;
        if (!opts.Enabled || opts.PermitLimit <= 0)
        {
            return new RateLimitDecision(true, opts.PermitLimit, opts.PermitLimit, 0);
        }

        if (!redis.IsConnected)
        {
            logger.LogWarning("Redis is not connected; failing open for rate limiting.");
            return new RateLimitDecision(true, opts.PermitLimit, opts.PermitLimit, 0);
        }

        try
        {
            var db = redis.GetDatabase();

            if (opts.Algorithm == RateLimitAlgorithm.FixedWindow)
            {
                var bucket = clock.GetUtcNow().ToUnixTimeSeconds() / Math.Max(1, opts.WindowSeconds);
                var key = (RedisKey)$"{opts.KeyPrefix}:rl:fw:{clientKey}:{bucket}";
                var result = (RedisValue[]?)await db.ScriptEvaluateAsync(
                    FixedWindowLua,
                    [key],
                    [opts.PermitLimit, Math.Max(1, opts.WindowSeconds)]);

                var count = (int)result![0];
                var ttl = (int)result[1];
                var allowed = count <= opts.PermitLimit;
                var remaining = Math.Max(0, opts.PermitLimit - count);
                return new RateLimitDecision(allowed, opts.PermitLimit, remaining, allowed ? 0 : Math.Max(1, ttl));
            }
            else
            {
                var nowMs = clock.GetUtcNow().ToUnixTimeMilliseconds();
                var windowMs = Math.Max(1, opts.WindowSeconds) * 1000L;
                var key = (RedisKey)$"{opts.KeyPrefix}:rl:sw:{clientKey}";
                var member = $"{nowMs}-{Guid.NewGuid():N}";

                var result = (RedisValue[]?)await db.ScriptEvaluateAsync(
                    SlidingWindowLua,
                    [key],
                    [nowMs, windowMs, opts.PermitLimit, member]);

                var allowed = (int)result![0] == 1;
                var remaining = Math.Max(0, (int)result[1]);
                var retryAfter = (int)result[2];
                return new RateLimitDecision(allowed, opts.PermitLimit, remaining, retryAfter);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Redis rate limit check failed; failing open.");
            return new RateLimitDecision(true, opts.PermitLimit, opts.PermitLimit, 0);
        }
    }
}

using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace PayFlow.Api.RateLimiting;

public sealed class RateLimitingMiddleware(
    RequestDelegate next,
    RedisRateLimiter limiter,
    IProblemDetailsService problemDetails,
    IOptionsMonitor<RateLimitingOptions> optionsMonitor)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (!optionsMonitor.CurrentValue.Enabled || context.Request.Path.StartsWithSegments("/health"))
        {
            await next(context);
            return;
        }

        var userId = context.User.FindFirst("sub")?.Value;
        var clientKey = !string.IsNullOrEmpty(userId)
            ? $"user:{userId}"
            : $"ip:{context.Connection.RemoteIpAddress?.ToString() ?? "unknown"}";

        var decision = await limiter.CheckAsync(clientKey, context.RequestAborted);

        context.Response.Headers["X-RateLimit-Limit"] = decision.Limit.ToString();
        context.Response.Headers["X-RateLimit-Remaining"] = decision.Remaining.ToString();

        if (!decision.Allowed)
        {
            context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
            context.Response.Headers["Retry-After"] = decision.RetryAfterSeconds.ToString();

            await problemDetails.TryWriteAsync(new ProblemDetailsContext
            {
                HttpContext = context,
                ProblemDetails = new ProblemDetails
                {
                    Status = StatusCodes.Status429TooManyRequests,
                    Title = "Too many requests",
                    Detail = $"Rate limit exceeded. Retry after {decision.RetryAfterSeconds} seconds."
                }
            });
            return;
        }

        await next(context);
    }
}

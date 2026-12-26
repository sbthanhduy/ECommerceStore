using Microsoft.Extensions.Diagnostics.HealthChecks;
using StackExchange.Redis;

namespace API.RequestHelpers;

public class RedisHealthCheck(IConnectionMultiplexer redis) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var latency = await redis.GetDatabase().PingAsync();

        return HealthCheckResult.Healthy($"{latency.TotalMilliseconds:0} ms");
    }
}

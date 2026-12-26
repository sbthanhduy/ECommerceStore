using StackExchange.Redis;

namespace API.SignalR;

public static class NotificationExtensions
{
    /// <summary>
    /// Notifications travel through Redis, so they reach the customer whichever server they are connected to.
    /// </summary>
    public static IServiceCollection AddStoreNotifications(this IServiceCollection services, string redisConnection)
    {
        services.AddSignalR().AddStackExchangeRedis(redisConnection, options =>
        {
            options.Configuration.ChannelPrefix = RedisChannel.Literal("skinet");
            // Start without Redis and connect once it is back
            options.Configuration.AbortOnConnectFail = false;
        });

        return services;
    }
}

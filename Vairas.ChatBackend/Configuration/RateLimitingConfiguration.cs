namespace Vairas.ChatBackend.Configuration;

public static class RateLimitingConfiguration
{
    /// <summary>How many messages one person may send within <see cref="Window"/>.</summary>
    private const int MessagesPerWindow = 20;

    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    /// <summary>The partition of a request that names no person; it never gets past authentication anyway.</summary>
    private const string UnknownCaller = "unknown";

    public static IServiceCollection AddMessageRateLimiting(this IServiceCollection services)
    {
        services.AddRateLimiter(options =>
        {
            options.AddPolicy(AuthorizationPolicies.MessageRateLimit, http =>
                RateLimitPartition.GetFixedWindowLimiter(
                    http.User.FindFirstValue(SecurityConstants.SubjectClaim) ?? UnknownCaller,
                    _ =>
                        new()
                        {
                            PermitLimit = MessagesPerWindow,
                            QueueLimit = 0,
                            Window = Window,
                        }
                )
            );
            options.OnRejected = (context, _) =>
            {
                context.HttpContext.Response.Headers.RetryAfter = ((int)Window.TotalSeconds).ToString(
                    CultureInfo.InvariantCulture
                );
                return new ValueTask(
                    context.HttpContext.WriteProblemAsync(
                        StatusCodes.Status429TooManyRequests,
                        ApiErrorCodes.RateLimited,
                        ApiConstants.RequestNotCompletedTitle
                    )
                );
            };
        });
        return services;
    }
}

namespace Vairas.ChatBackend.Configuration;

public static class AuthorizationConfiguration
{
    public static IServiceCollection AddChatAuthorization(this IServiceCollection services)
    {
        services
            .AddAuthorizationBuilder()
            .AddPolicy(AuthorizationPolicies.User, policy =>
                policy.AddAuthenticationSchemes(SecurityConstants.UserScheme).RequireAuthenticatedUser()
            )
            .AddPolicy(AuthorizationPolicies.LessonAuthorize, policy =>
                policy
                    .AddAuthenticationSchemes(SecurityConstants.WorkloadScheme)
                    .RequireAuthenticatedUser()
                    .RequireAssertion(context =>
                        context.User.FindFirstValue(SecurityConstants.SubjectClaim)
                            == SecurityConstants.SchedulingClient
                        && MayUseScope(context, LessonActions.AuthorizationScope)
                    )
            )
            .AddPolicy(AuthorizationPolicies.ConfirmationRead, policy =>
                policy
                    .AddAuthenticationSchemes(SecurityConstants.WorkloadScheme)
                    .RequireAuthenticatedUser()
                    .RequireAssertion(context => MayUseScope(context, SecurityConstants.ConfirmationValidateScope))
            );
        return services;
    }

    /// <summary>
    /// A workload may use a scope when the configuration allows that scope to that client and its token carries it.
    /// The token alone is not enough: the list of clients is the decision of this service.
    /// </summary>
    private static bool MayUseScope(AuthorizationHandlerContext context, string scope)
    {
        var caller = context.User.FindFirstValue(SecurityConstants.SubjectClaim);
        var settings = (context.Resource as HttpContext)
            ?.RequestServices.GetRequiredService<IOptions<JwtOptions>>()
            .Value;
        return caller is not null
            && settings is not null
            && settings.WorkloadClients.TryGetValue(caller, out var allowed)
            && allowed.Contains(scope, StringComparer.Ordinal)
            && context
                .User.FindAll(SecurityConstants.ScopeClaim)
                .SelectMany(claim => claim.Value.Split(' '))
                .Contains(scope, StringComparer.Ordinal);
    }
}

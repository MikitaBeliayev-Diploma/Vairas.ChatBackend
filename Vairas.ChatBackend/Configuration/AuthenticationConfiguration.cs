namespace Vairas.ChatBackend.Configuration;

/// <summary>Bearer validation for user tokens and internal workload tokens.</summary>
public static class AuthenticationConfiguration
{
    private static readonly TimeSpan ClockSkew = TimeSpan.FromSeconds(30);

    public static IServiceCollection AddBearerAuthentication(this IServiceCollection services)
    {
        var authentication = services.AddAuthentication(SecurityConstants.UserScheme);
        AddScheme(services, authentication, SecurityConstants.UserScheme, SecurityConstants.UserAudience);
        AddScheme(services, authentication, SecurityConstants.WorkloadScheme, SecurityConstants.WorkloadAudience);
        return services;
    }

    private static void AddScheme(
        IServiceCollection services,
        AuthenticationBuilder authentication,
        string scheme,
        string audience
    )
    {
        authentication.AddJwtBearer(scheme, _ => { });
        services
            .AddOptions<JwtBearerOptions>(scheme)
            .Configure<IOptions<JwtOptions>>((bearer, jwt) => Configure(bearer, jwt.Value, scheme, audience));
    }

    private static void Configure(JwtBearerOptions options, JwtOptions settings, string scheme, string audience)
    {
        options.Authority = settings.Authority;
        options.MapInboundClaims = false;
        options.RequireHttpsMetadata = true;
        options.IncludeErrorDetails = false;
        options.TokenValidationParameters = new()
        {
            ValidateIssuer = true,
            ValidIssuer = settings.Issuer,
            ValidateAudience = true,
            ValidAudience = audience,
            ValidateIssuerSigningKey = true,
            RequireSignedTokens = true,
            ValidateLifetime = true,
            RequireExpirationTime = true,
            ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
            ClockSkew = ClockSkew,
        };
        options.Events = new()
        {
            OnTokenValidated = context =>
            {
                // A user token has to name exactly one identity and one session; the services act for both.
                if (
                    scheme == SecurityConstants.UserScheme
                    && (
                        !NamesOneId(context.Principal!, SecurityConstants.SubjectClaim)
                        || !NamesOneId(context.Principal!, SecurityConstants.SessionClaim)
                    )
                )
                {
                    context.Fail("Invalid user binding.");
                }

                return Task.CompletedTask;
            },
            OnChallenge = context =>
            {
                context.HandleResponse();
                context.Response.Headers.WWWAuthenticate = SecurityConstants.BearerScheme;
                return context.HttpContext.WriteProblemAsync(
                    StatusCodes.Status401Unauthorized,
                    ApiErrorCodes.AuthenticationRequired,
                    ApiConstants.RequestNotCompletedTitle
                );
            },
            OnForbidden = context =>
                context.HttpContext.WriteProblemAsync(
                    StatusCodes.Status403Forbidden,
                    ApiErrorCodes.AccessDenied,
                    ApiConstants.RequestNotCompletedTitle
                ),
        };
    }

    private static bool NamesOneId(ClaimsPrincipal user, string claim)
    {
        return user.FindAll(claim).ToArray() is { Length: 1 } values
            && Guid.TryParse(values[0].Value, out var id)
            && id != Guid.Empty;
    }
}

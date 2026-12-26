namespace Vairas.ChatBackend.Configuration;

public static class ExceptionHandlingConfiguration
{
    public static IServiceCollection AddExceptionHandling(this IServiceCollection services)
    {
        services.Configure<ApiBehaviorOptions>(options =>
        {
            // Every problem response is written in the one format of the service, not in the default of MVC.
            options.SuppressMapClientErrors = true;
            options.InvalidModelStateResponseFactory = _ => new InvalidRequestResult();
        });
        services.AddProblemDetails();
        services.AddExceptionHandler<ApiExceptionHandler>();
        return services;
    }

    /// <summary>An error status that was set without a body, such as an unknown path, is answered with a problem too.</summary>
    public static WebApplication UseProblemStatusCodePages(this WebApplication app)
    {
        app.UseStatusCodePages(context =>
            context.HttpContext.WriteProblemAsync(
                context.HttpContext.Response.StatusCode,
                ApiErrorCodes.HttpError,
                ApiConstants.RequestNotCompletedTitle
            )
        );
        return app;
    }
}

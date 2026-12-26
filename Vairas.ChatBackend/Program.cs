if (await StartupCommands.TryRunAsync(args))
{
    return;
}

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.AddHardenedKestrel();
builder.Logging.AddJsonLogging();

// The connection string is read when the first database context is created, so a host built for a test can still
// replace the configuration. DatabaseOptionsValidator stops the service at startup when the string is missing.
builder
    .Services.AddBusiness()
    .AddPersistence(provider => provider.GetRequiredService<IOptions<DatabaseOptions>>().Value.Chat)
    .AddApi(builder.Configuration);

var app = builder.Build();

app.UseMiddleware<CorrelationMiddleware>();
app.UseMiddleware<RequestLogMiddleware>();
app.UseExceptionHandler();
app.UseProblemStatusCodePages();
app.UseMiddleware<TransportSecurityMiddleware>();
app.UseRouting();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();
app.UseMiddleware<ConfirmationOriginMiddleware>();
app.MapControllers();
app.MapServiceHealthChecks();
app.MapOpenApiDocument();

await app.RunAsync();

public partial class Program;

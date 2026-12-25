namespace Vairas.ChatBackend.Configuration;

/// <summary>
/// Strict JSON contract: no integer enums, no unknown members, no duplicate properties. The controllers and the
/// OpenAPI document read the same settings.
/// </summary>
public static class ConfigureJsonSerialization
{
    public static IServiceCollection AddStrictJsonSerialization(this IServiceCollection services)
    {
        services.ConfigureHttpJsonOptions(options => MakeStrict(options.SerializerOptions));
        services
            .AddControllers(options =>
            {
                // The services decide what a valid value is; the HTTP layer rejects only what it cannot read.
                options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
                options.ModelMetadataDetailsProviders.Add(
                    new SuppressChildValidationMetadataProvider(typeof(JsonElement))
                );
                // A request body is read as application/json and as nothing else, as the contract says.
                foreach (var formatter in options.InputFormatters.OfType<SystemTextJsonInputFormatter>())
                {
                    formatter.SupportedMediaTypes.Clear();
                    formatter.SupportedMediaTypes.Add(MediaTypeNames.Application.Json);
                }
            })
            .ConfigureApiBehaviorOptions(options =>
            {
                // Every problem response is written in the one format of the service, not in the default of MVC.
                options.SuppressMapClientErrors = true;
                options.InvalidModelStateResponseFactory = _ => new InvalidRequestResult();
            })
            .AddJsonOptions(options => MakeStrict(options.JsonSerializerOptions));
        return services;
    }

    private static void MakeStrict(JsonSerializerOptions json)
    {
        json.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow;
        json.AllowDuplicateProperties = false;
        json.PropertyNameCaseInsensitive = false;
        json.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
    }
}

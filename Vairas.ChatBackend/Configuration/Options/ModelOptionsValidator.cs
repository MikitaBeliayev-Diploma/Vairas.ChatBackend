namespace Vairas.ChatBackend.Configuration.Options;

/// <summary>A disabled model needs no endpoint; real personal data is never allowed in this stage.</summary>
public sealed class ModelOptionsValidator : IValidateOptions<ModelOptions>
{
    public ValidateOptionsResult Validate(string? name, ModelOptions options)
    {
        return options.RealPersonalDataEnabled || options.Enabled && !IsSyntheticCloud(options)
            ? ValidateOptionsResult.Fail("This release supports explicitly configured synthetic-only cloud generation.")
            : ValidateOptionsResult.Success;
    }

    /// <summary>An enabled model has to be allowed explicitly and to name its endpoint, deployment and region.</summary>
    private static bool IsSyntheticCloud(ModelOptions options)
    {
        return options.AllowSyntheticCloud
            && HttpsOrigin.IsValid(options.Endpoint)
            && !string.IsNullOrWhiteSpace(options.Deployment)
            && !string.IsNullOrWhiteSpace(options.Region);
    }
}

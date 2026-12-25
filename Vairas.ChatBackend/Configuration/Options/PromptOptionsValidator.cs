using Microsoft.Extensions.Options;
using Vairas.ChatBackend.Integrations;

namespace Vairas.ChatBackend.Configuration.Options;

/// <summary>Fails start-up when a template is missing, empty, too large or uses an unknown placeholder.</summary>
public sealed class PromptOptionsValidator : IValidateOptions<PromptOptions>
{
    public ValidateOptionsResult Validate(string? name, PromptOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.Version) || options.Version.Length > 100)
        {
            return ValidateOptionsResult.Fail("Prompt:Version is required and limited to 100 characters.");
        }

        var problem = PromptLibrary.Problem(options);
        return problem is null ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(problem);
    }
}

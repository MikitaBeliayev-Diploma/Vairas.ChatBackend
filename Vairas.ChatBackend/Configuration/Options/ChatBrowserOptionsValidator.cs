namespace Vairas.ChatBackend.Configuration.Options;

public sealed class ChatBrowserOptionsValidator : IValidateOptions<ChatBrowserOptions>
{
    public ValidateOptionsResult Validate(string? name, ChatBrowserOptions options)
    {
        return options.BrowserOrigins.Length == 0 || options.BrowserOrigins.Any(origin => !IsExactOrigin(origin))
            ? ValidateOptionsResult.Fail("Configure exact HTTPS confirmation origins.")
            : ValidateOptionsResult.Success;
    }

    /// <summary>Scheme, host and port and nothing after them: the value is compared with the Origin header as text.</summary>
    private static bool IsExactOrigin(string origin)
    {
        return HttpsOrigin.IsValid(origin) && new Uri(origin).GetLeftPart(UriPartial.Authority) == origin;
    }
}

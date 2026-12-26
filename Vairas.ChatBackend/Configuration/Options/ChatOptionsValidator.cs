namespace Vairas.ChatBackend.Configuration.Options;

public sealed class ChatOptionsValidator : IValidateOptions<ChatOptions>
{
    public ValidateOptionsResult Validate(string? name, ChatOptions options)
    {
        if (
            options.RunSeconds is < 1 or > 60
            || options.ModelSeconds is < 1 or > 20
            || options.PreviewSeconds is < 1 or > 300
            || options.MaxToolCalls is < 1 or > 4
        )
        {
            return ValidateOptionsResult.Fail("Invalid bounded Chat limits.");
        }

        // Without the rules of the zone the assistant cannot tell which instant a clock time names.
        return SchoolTime.Known(options.TimeZone)
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(
                "Chat:TimeZone must be an IANA time zone this host has rules for, for example Europe/Vilnius."
            );
    }
}

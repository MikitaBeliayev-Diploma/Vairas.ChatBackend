using Microsoft.Extensions.Options;
using Vairas.ChatBackend.Business;

namespace Vairas.ChatBackend.Configuration.Options;

public sealed class ChatOptionsValidator : IValidateOptions<ChatOptions>
{
    public ValidateOptionsResult Validate(string? name, ChatOptions o) =>
        o.RunSeconds is < 1 or > 60
        || o.ModelSeconds is < 1 or > 20
        || o.PreviewSeconds is < 1 or > 300
        || o.MaxToolCalls is < 1 or > 4
            ? ValidateOptionsResult.Fail("Invalid bounded Chat limits.")
        // Without the rules of the zone the assistant cannot tell which instant a clock time names.
        : SchoolTime.Known(o.TimeZone) ? ValidateOptionsResult.Success
        : ValidateOptionsResult.Fail(
            "Chat:TimeZone must be an IANA time zone this host has rules for, for example Europe/Vilnius."
        );
}

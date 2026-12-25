namespace Vairas.ChatBackend.Business.Services;

/// <summary>Checks of single values that arrive with a request.</summary>
public static class InputRules
{
    public static void RequireId(Guid value)
    {
        if (value == Guid.Empty)
        {
            throw new BadRequestException(FailureReasons.ValidationFailed);
        }
    }

    public static void RequireMessageText(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || Encoding.UTF8.GetByteCount(text) > ChatLimits.MessageBytes)
        {
            throw new BadRequestException(FailureReasons.MessageSizeInvalid);
        }

        RequireValidUnicode(text);
    }

    /// <summary>A surrogate without its pair cannot be written as UTF-8 and would be stored as something else.</summary>
    public static void RequireValidUnicode(string value)
    {
        for (var i = 0; i < value.Length; i++)
        {
            if (!char.IsSurrogate(value[i]))
            {
                continue;
            }

            if (!char.IsHighSurrogate(value[i]) || i + 1 == value.Length || !char.IsLowSurrogate(value[i + 1]))
            {
                throw new BadRequestException(FailureReasons.InvalidUnicode);
            }

            i++;
        }
    }
}

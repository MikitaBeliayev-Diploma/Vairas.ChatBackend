namespace Vairas.ChatBackend.Business.Services;

/// <summary>
/// A refusal a person can act on is handed back to the model as the result of the tool call, so the model can
/// explain the reason or ask for the missing detail. The run is aborted only when the assistant itself cannot go on.
/// </summary>
public static class Refusals
{
    private const string Instruction =
        "The action was not carried out. Tell the person the reason in plain words using this code, or ask for the missing detail. Do not repeat the call with invented values.";

    /// <summary>Invalid input, a denied or missing resource, a conflict, a broken rule of the owner.</summary>
    public static bool IsExplainable(VairasBaseException exception)
    {
        return exception
            is BadRequestException
                or ForbiddenException
                or NotFoundException
                or ConflictException
                or UnprocessableEntityException;
    }

    /// <summary>What the model reads in place of the result of the refused tool call.</summary>
    public static string ForModel(VairasBaseException exception)
    {
        return Wire.Element(
                new
                {
                    refused = true,
                    code = exception.Reason.Code,
                    instruction = Instruction,
                }
            )
            .GetRawText();
    }
}

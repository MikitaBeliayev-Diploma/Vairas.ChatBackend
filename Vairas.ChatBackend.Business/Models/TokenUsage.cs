namespace Vairas.ChatBackend.Business.Models;

/// <summary>
/// The tokens of all model calls of a run. A total is known only when every call reported its count; otherwise it is
/// stored as unknown rather than as a number that is too small.
/// </summary>
public sealed class TokenUsage
{
    private long input;
    private long output;
    private bool inputKnown = true;
    private bool outputKnown = true;

    public long? Input => inputKnown ? input : null;

    public long? Output => outputKnown ? output : null;

    public void Add(ModelTurn turn)
    {
        if (turn.InputTokens is long inputTokens && inputTokens >= 0)
        {
            input = checked(input + inputTokens);
        }
        else
        {
            inputKnown = false;
        }

        if (turn.OutputTokens is long outputTokens && outputTokens >= 0)
        {
            output = checked(output + outputTokens);
        }
        else
        {
            outputKnown = false;
        }
    }
}

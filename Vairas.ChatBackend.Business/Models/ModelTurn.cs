namespace Vairas.ChatBackend.Business.Models;

/// <param name="ContentFiltered">The model provider's content filter blocked the prompt or the answer; no text or call is usable.</param>
public sealed record ModelTurn(
    string? Text,
    IReadOnlyList<ModelCall> Calls,
    long? InputTokens = null,
    long? OutputTokens = null,
    bool ContentFiltered = false
);

using System.Text.Json;
using System.Text.Json.Serialization;
using Vairas.ChatBackend.Domain;

namespace Vairas.ChatBackend.Business;

/// <param name="ContentFiltered">The model provider's content filter blocked the prompt or the answer; no text or call is usable.</param>
public sealed record ModelTurn(
    string? Text,
    IReadOnlyList<ModelCall> Calls,
    long? InputTokens = null,
    long? OutputTokens = null,
    bool ContentFiltered = false
);

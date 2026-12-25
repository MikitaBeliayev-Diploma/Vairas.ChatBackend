namespace Vairas.ChatBackend.Business.Models;

public sealed record ModelMessage(
    string Role,
    string? Text = null,
    IReadOnlyList<ModelCall>? Calls = null,
    string? CallId = null
);

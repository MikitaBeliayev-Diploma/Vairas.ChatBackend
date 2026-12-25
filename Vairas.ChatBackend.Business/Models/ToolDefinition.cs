namespace Vairas.ChatBackend.Business.Models;

public sealed record ToolDefinition(string Name, string Description, JsonElement Schema, bool Preview);

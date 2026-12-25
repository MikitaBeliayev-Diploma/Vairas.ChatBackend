namespace Vairas.ChatBackend.Business.Models;

public sealed record ToolResult(JsonElement Value, OwnerPreview? Preview = null);

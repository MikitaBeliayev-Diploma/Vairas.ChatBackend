namespace Vairas.ChatBackend.Business.Models;

public sealed record OwnerPreview(
    string PreviewVersion,
    string Kind,
    JsonElement Arguments,
    JsonElement SourceRevisions,
    JsonElement Display
);

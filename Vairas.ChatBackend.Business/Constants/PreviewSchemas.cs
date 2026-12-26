namespace Vairas.ChatBackend.Business.Constants;

/// <summary>
/// The kinds of document stored with a prepared action. The name is part of the document and of its hash, so a name
/// is never changed: a new shape gets a new name.
/// </summary>
public static class PreviewSchemas
{
    /// <summary>An action that is shown and confirmed but cannot be carried out from the conversation.</summary>
    public const string Consent = "vairas-chat-preview-consent/1";

    /// <summary>An action that is carried out after the person confirms it.</summary>
    public const string ConfirmedLessonAction = "vairas-chat-confirmed-lesson-action/1";

    /// <summary>An action the owner refused to prepare; kept for the audit only.</summary>
    public const string Refused = "vairas-chat-preview-refused/1";
}

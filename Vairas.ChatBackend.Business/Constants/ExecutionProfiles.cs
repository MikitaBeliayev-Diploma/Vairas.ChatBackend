namespace Vairas.ChatBackend.Business.Constants;

/// <summary>What a conversation may do with a prepared action.</summary>
public static class ExecutionProfiles
{
    /// <summary>The action is shown and the confirmation recorded; nothing is carried out.</summary>
    public const string PreviewOnly = "PreviewOnlyV1";

    /// <summary>A confirmed lesson booking or move is carried out by the scheduling service.</summary>
    public const string ConfirmedLessonActions = LessonActions.Profile;
}

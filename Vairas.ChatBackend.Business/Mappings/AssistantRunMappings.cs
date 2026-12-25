namespace Vairas.ChatBackend.Business.Mappings;

public static class AssistantRunMappings
{
    public static RunDto ToDto(this AssistantRun run)
    {
        return new(run.Id, run.Status.ToString(), run.ErrorCode, run.ResponseMessageId);
    }
}

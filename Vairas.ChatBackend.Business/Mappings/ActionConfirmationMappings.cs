namespace Vairas.ChatBackend.Business.Mappings;

public static class ActionConfirmationMappings
{
    /// <summary>The confirmation has no identifier of its own: an action has at most one, so it is named by the action.</summary>
    public static ApprovalDto ToDto(this ActionConfirmation confirmation, ToolInvocation invocation)
    {
        return new(
            invocation.Id,
            invocation.Id,
            invocation.OperationId,
            confirmation.ConfirmedAt,
            invocation.ExpiresAt!.Value
        );
    }
}

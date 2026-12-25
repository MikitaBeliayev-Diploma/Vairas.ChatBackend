namespace Vairas.ChatBackend.Business.Services;

public sealed class ConversationLifecycle(
    IConversationRepository conversations,
    IAssistantRunRepository runs,
    IToolInvocationRepository invocations,
    IChatAdmission admission,
    TimeProvider clock
) : IConversationLifecycle
{
    private DateTimeOffset Now => StoredTime.Now(clock);

    public async Task<Conversation> LoadAsync(
        IUnitOfWorkTransaction transaction,
        Guid schoolId,
        Guid id,
        ChatActor actor,
        SchoolAccess access,
        CancellationToken ct
    )
    {
        InputRules.RequireId(id);
        admission.EnsureFresh(actor, access);
        var conversation = await conversations.FindOwnedAsync(schoolId, id, actor.UserId, ct)
            ?? throw new NotFoundException(FailureReasons.ResourceNotAvailable);
        if (access.Allowed && conversation.AccessStamp == access.AccessStamp)
        {
            return conversation;
        }

        if (conversation.IsOpen)
        {
            await CloseAsync(transaction, conversation, FailureReasons.AccessChanged.Code, ct);
            await transaction.CommitAsync(ct);
        }

        throw new NotFoundException(FailureReasons.ResourceNotAvailable);
    }

    public async Task CloseAsync(
        IUnitOfWorkTransaction transaction,
        Conversation conversation,
        string reasonCode,
        CancellationToken ct
    )
    {
        var schoolId = conversation.SchoolId;
        foreach (var invocation in await invocations.ListUnfinishedOfConversationAsync(schoolId, conversation.Id, ct))
        {
            invocation.Abandon(reasonCode, Now);
        }

        foreach (var run in await runs.ListActiveAsync(schoolId, conversation.Id, ct))
        {
            run.Cancel(reasonCode, Now);
        }

        // The database lets a conversation be archived only when nothing in it is open any more.
        await transaction.SaveAsync(ct);
        conversation.Archive(Now);
    }

    public async Task RecoverExpiredAsync(
        IUnitOfWorkTransaction transaction,
        Guid schoolId,
        Guid conversationId,
        CancellationToken ct
    )
    {
        foreach (var run in await runs.ListOverdueAsync(schoolId, conversationId, Now, ct))
        {
            foreach (var invocation in await invocations.ListUnfinishedOfRunAsync(schoolId, run.Id, ct))
            {
                invocation.Interrupt(FailureReasons.RunInterrupted.Code, Now);
            }

            run.Fail(FailureReasons.RunInterrupted.Code, Now);
        }

        var awaiting = await invocations.ListActionsAwaitingDecisionAsync(schoolId, conversationId, ct);
        foreach (var invocation in awaiting.Where(i => i.ExpiresAt <= Now))
        {
            invocation.Expire(Now);
        }

        await transaction.SaveAsync(ct);
    }
}

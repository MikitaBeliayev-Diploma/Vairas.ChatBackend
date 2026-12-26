namespace Vairas.ChatBackend.Business.Tests.Infrastructure;

/// <summary>
/// The rows a test works with, behind mocks of the repositories and of the unit of work. It keeps what the services
/// rely on in the real database: a transaction sees its own copy of the rows, a commit replaces the stored rows with
/// that copy, anything else is forgotten, and a person sees only the conversations they own in the school of the
/// transaction.
/// </summary>
public sealed class TestDatabase
{
    private const int MaxRows = 100;
    private const int MaxRowsOfConversation = 1000;

    private readonly SemaphoreSlim gate = new(1);
    private Dictionary<Type, List<object>> stored = [];
    private Dictionary<Type, List<object>>? open;
    private Guid school;
    private Guid user;

    public TestDatabase()
    {
        SetUpUnitOfWork();
        SetUpConversations();
        SetUpMessages();
        SetUpRuns();
        SetUpToolInvocations();
        SetUpConfirmations();
        SetUpAudit();
        ModelDeployments
            .Setup(r => r.FindEnabledAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Model.Enabled ? Model : null);
    }

    public ModelDeployment Model { get; } =
        new()
        {
            Id = Guid.NewGuid(),
            Enabled = true,
            Provider = "Fixture",
            DeploymentName = "synthetic",
            Region = "local",
            EndpointConfigKey = "Model:Endpoint",
            CredentialSecretRef = "Model:Credential",
            ConfigurationVersion = 1,
            ModelName = "synthetic",
            CreatedAt = DateTimeOffset.UtcNow,
        };

    public Mock<IUnitOfWork> UnitOfWork { get; } = new();

    public Mock<IConversationRepository> Conversations { get; } = new();

    public Mock<IChatMessageRepository> Messages { get; } = new();

    public Mock<IAssistantRunRepository> Runs { get; } = new();

    public Mock<IToolInvocationRepository> ToolInvocations { get; } = new();

    public Mock<IActionConfirmationRepository> Confirmations { get; } = new();

    public Mock<IModelDeploymentRepository> ModelDeployments { get; } = new();

    public Mock<IAuditRepository> Audit { get; } = new();

    /// <summary>The committed rows of one kind.</summary>
    public IReadOnlyList<T> Rows<T>()
    {
        return stored.TryGetValue(typeof(T), out var list) ? list.Cast<T>().ToArray() : [];
    }

    /// <summary>Puts the mocks in place of the repositories and of the unit of work.</summary>
    public void Register(IServiceCollection services)
    {
        services.AddSingleton(UnitOfWork.Object);
        services.AddSingleton(Conversations.Object);
        services.AddSingleton(Messages.Object);
        services.AddSingleton(Runs.Object);
        services.AddSingleton(ToolInvocations.Object);
        services.AddSingleton(Confirmations.Object);
        services.AddSingleton(ModelDeployments.Object);
        services.AddSingleton(Audit.Object);
    }

    private void SetUpUnitOfWork()
    {
        UnitOfWork
            .Setup(u =>
                u.BeginTransactionAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Guid>(),
                    It.IsAny<bool>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(
                async (Guid schoolId, Guid userId, bool write, CancellationToken ct) =>
                {
                    // One transaction at a time, as the advisory lock of the real database does for one person.
                    await gate.WaitAsync(ct);
                    school = schoolId;
                    user = userId;
                    open = stored.ToDictionary(pair => pair.Key, pair => pair.Value.Select(Copy).ToList());
                    return Transaction(write);
                }
            );
    }

    private IUnitOfWorkTransaction Transaction(bool write)
    {
        var rows = open!;
        var closed = false;
        var transaction = new Mock<IUnitOfWorkTransaction>();
        transaction.Setup(t => t.SaveAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        transaction
            .Setup(t => t.CommitAsync(It.IsAny<CancellationToken>()))
            .Returns(() =>
            {
                if (write)
                {
                    stored = rows;
                }

                return Task.CompletedTask;
            });
        transaction
            .Setup(t => t.DisposeAsync())
            .Returns(() =>
            {
                if (!closed)
                {
                    closed = true;
                    open = null;
                    gate.Release();
                }

                return ValueTask.CompletedTask;
            });
        return transaction.Object;
    }

    private static object Copy(object row)
    {
        return JsonSerializer.Deserialize(
            JsonSerializer.Serialize(row, row.GetType(), Wire.Json),
            row.GetType(),
            Wire.Json
        )!;
    }

    private List<object> Table<T>()
    {
        var rows = open ?? throw new InvalidOperationException("A repository was used outside a transaction.");
        return rows.TryGetValue(typeof(T), out var list) ? list : rows[typeof(T)] = [];
    }

    /// <summary>What row-level security shows: the conversations the person owns in the school, and their rows.</summary>
    private IEnumerable<Conversation> VisibleConversations()
    {
        return Table<Conversation>().Cast<Conversation>().Where(c => c.SchoolId == school && c.OwnerUserId == user);
    }

    private IEnumerable<T> Visible<T>(Func<T, Guid> conversationId)
    {
        var visible = VisibleConversations().Select(c => c.Id).ToHashSet();
        return Table<T>().Cast<T>().Where(row => visible.Contains(conversationId(row)));
    }

    private IEnumerable<ChatMessage> VisibleMessages(Guid schoolId, Guid conversationId)
    {
        return Visible<ChatMessage>(m => m.ConversationId)
            .Where(m => m.SchoolId == schoolId && m.ConversationId == conversationId);
    }

    private IEnumerable<AssistantRun> VisibleRuns(Guid schoolId, Guid conversationId)
    {
        return Visible<AssistantRun>(r => r.ConversationId)
            .Where(r => r.SchoolId == schoolId && r.ConversationId == conversationId)
            .OrderBy(r => r.CreatedAt)
            .ThenBy(r => r.Id);
    }

    private IEnumerable<ToolInvocation> VisibleInvocations(Guid schoolId)
    {
        return Visible<ToolInvocation>(i => i.ConversationId)
            .Where(i => i.SchoolId == schoolId)
            .OrderBy(i => i.CreatedAt)
            .ThenBy(i => i.Id);
    }

    private void SetUpConversations()
    {
        Conversations
            .Setup(r => r.FindAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(
                (Guid schoolId, Guid id, CancellationToken _) =>
                    VisibleConversations().SingleOrDefault(c => c.SchoolId == schoolId && c.Id == id)
            );
        Conversations
            .Setup(r =>
                r.FindOwnedAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(
                (Guid schoolId, Guid id, Guid owner, CancellationToken _) =>
                    VisibleConversations()
                        .SingleOrDefault(c => c.SchoolId == schoolId && c.Id == id && c.OwnerUserId == owner)
            );
        Conversations
            .Setup(r =>
                r.FindByCreationRequestAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Guid>(),
                    It.IsAny<Guid>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(
                (Guid schoolId, Guid owner, Guid request, CancellationToken _) =>
                    VisibleConversations()
                        .SingleOrDefault(c =>
                            c.SchoolId == schoolId && c.OwnerUserId == owner && c.CreationRequestId == request
                        )
            );
        // The two key lookups see the conversations of the person in every school, as the database functions do.
        Conversations
            .Setup(r => r.IsCreationRequestUsedAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(
                (Guid owner, Guid request, CancellationToken _) =>
                    Table<Conversation>()
                        .Cast<Conversation>()
                        .Any(c => c.OwnerUserId == owner && c.CreationRequestId == request)
            );
        Conversations
            .Setup(r => r.IsArchiveRequestUsedAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(
                (Guid owner, Guid request, CancellationToken _) =>
                    Table<Conversation>()
                        .Cast<Conversation>()
                        .Any(c => c.OwnerUserId == owner && c.ArchiveRequestId == request)
            );
        Conversations
            .Setup(r =>
                r.ListOwnedAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Guid>(),
                    It.IsAny<string>(),
                    It.IsAny<DateTimeOffset?>(),
                    It.IsAny<Guid?>(),
                    It.IsAny<int>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(
                (
                    Guid schoolId,
                    Guid owner,
                    string stamp,
                    DateTimeOffset? before,
                    Guid? beforeId,
                    int limit,
                    CancellationToken _
                ) =>
                    VisibleConversations()
                        .Where(c => c.SchoolId == schoolId && c.OwnerUserId == owner && c.AccessStamp == stamp)
                        .Where(c =>
                            before == null
                            || c.CreatedAt < before
                            || c.CreatedAt == before && c.Id.CompareTo(beforeId!.Value) < 0
                        )
                        .OrderByDescending(c => c.CreatedAt)
                        .ThenByDescending(c => c.Id)
                        .Take(limit)
                        .ToArray()
            );
        Conversations
            .Setup(r => r.Add(It.IsAny<Conversation>()))
            .Callback((Conversation row) => Table<Conversation>().Add(row));
    }

    private void SetUpMessages()
    {
        Messages
            .Setup(r =>
                r.FindAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(
                (Guid schoolId, Guid conversationId, Guid id, CancellationToken _) =>
                    VisibleMessages(schoolId, conversationId).SingleOrDefault(m => m.Id == id)
            );
        Messages
            .Setup(r =>
                r.FindByClientRequestAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Guid>(),
                    It.IsAny<Guid>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(
                (Guid schoolId, Guid conversationId, Guid request, CancellationToken _) =>
                    VisibleMessages(schoolId, conversationId).SingleOrDefault(m => m.ClientRequestId == request)
            );
        Messages
            .Setup(r => r.FindLatestAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(
                (Guid schoolId, Guid conversationId, CancellationToken _) =>
                    VisibleMessages(schoolId, conversationId).OrderByDescending(m => m.SequenceNo).FirstOrDefault()
            );
        Messages
            .Setup(r =>
                r.ListAfterAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Guid>(),
                    It.IsAny<long>(),
                    It.IsAny<int>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(
                (Guid schoolId, Guid conversationId, long after, int limit, CancellationToken _) =>
                    VisibleMessages(schoolId, conversationId)
                        .Where(m => m.SequenceNo > after)
                        .OrderBy(m => m.SequenceNo)
                        .Take(limit)
                        .ToArray()
            );
        Messages
            .Setup(r =>
                r.ListLatestOfUserAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Guid>(),
                    It.IsAny<int>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(
                (Guid schoolId, Guid conversationId, int limit, CancellationToken _) =>
                    VisibleMessages(schoolId, conversationId)
                        .Where(m => m.Role == MessageRole.User)
                        .OrderByDescending(m => m.SequenceNo)
                        .Take(limit)
                        .ToArray()
            );
        Messages
            .Setup(r => r.Add(It.IsAny<ChatMessage>()))
            .Callback((ChatMessage row) => Table<ChatMessage>().Add(row));
    }

    private void SetUpRuns()
    {
        Runs.Setup(r =>
                r.FindAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(
                (Guid schoolId, Guid conversationId, Guid id, CancellationToken _) =>
                    VisibleRuns(schoolId, conversationId).SingleOrDefault(r => r.Id == id)
            );
        Runs.Setup(r =>
                r.FindByTriggerMessageAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Guid>(),
                    It.IsAny<Guid>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(
                (Guid schoolId, Guid conversationId, Guid messageId, CancellationToken _) =>
                    VisibleRuns(schoolId, conversationId).SingleOrDefault(r => r.TriggerMessageId == messageId)
            );
        Runs.Setup(r => r.ListActiveAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(
                (Guid schoolId, Guid conversationId, CancellationToken _) =>
                    VisibleRuns(schoolId, conversationId).Where(r => r.IsActive).Take(MaxRows).ToArray()
            );
        Runs.Setup(r =>
                r.ListOverdueAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Guid>(),
                    It.IsAny<DateTimeOffset>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(
                (Guid schoolId, Guid conversationId, DateTimeOffset now, CancellationToken _) =>
                    VisibleRuns(schoolId, conversationId)
                        .Where(r => r.Status is RunStatus.Queued or RunStatus.Running && r.DeadlineAt <= now)
                        .Take(MaxRows)
                        .ToArray()
            );
        Runs.Setup(r => r.Add(It.IsAny<AssistantRun>())).Callback((AssistantRun row) => Table<AssistantRun>().Add(row));
    }

    private void SetUpToolInvocations()
    {
        ToolInvocations
            .Setup(r => r.FindAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(
                (Guid schoolId, Guid id, CancellationToken _) =>
                    VisibleInvocations(schoolId).SingleOrDefault(i => i.Id == id)
            );
        ToolInvocations
            .Setup(r => r.FindActionAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(
                (Guid schoolId, Guid id, CancellationToken _) =>
                    VisibleInvocations(schoolId).SingleOrDefault(i => i.Id == id && i.Effect == ToolEffect.Write)
            );
        ToolInvocations
            .Setup(r =>
                r.FindActionUnderwayAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Guid>(),
                    It.IsAny<Guid?>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(
                (Guid schoolId, Guid conversationId, Guid? exceptId, CancellationToken _) =>
                    VisibleInvocations(schoolId)
                        .SingleOrDefault(i =>
                            i.ConversationId == conversationId
                            && i.Effect == ToolEffect.Write
                            && i.IsUnderway
                            && i.Id != exceptId
                        )
            );
        ToolInvocations
            .Setup(r =>
                r.ListActionsAwaitingDecisionAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(
                (Guid schoolId, Guid conversationId, CancellationToken _) =>
                    VisibleInvocations(schoolId)
                        .Where(i =>
                            i.ConversationId == conversationId && i.Effect == ToolEffect.Write && i.AwaitsDecision
                        )
                        .Take(MaxRows)
                        .ToArray()
            );
        ToolInvocations
            .Setup(r => r.ListActionsOfRunAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(
                (Guid schoolId, Guid runId, CancellationToken _) =>
                    VisibleInvocations(schoolId)
                        .Where(i => i.RunId == runId && i.Effect == ToolEffect.Write)
                        .Take(MaxRows)
                        .ToArray()
            );
        ToolInvocations
            .Setup(r =>
                r.ListUnfinishedOfConversationAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(
                (Guid schoolId, Guid conversationId, CancellationToken _) =>
                    VisibleInvocations(schoolId)
                        .Where(i => i.ConversationId == conversationId && !i.IsFinished)
                        .Take(MaxRowsOfConversation)
                        .ToArray()
            );
        ToolInvocations
            .Setup(r => r.ListUnfinishedOfRunAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(
                (Guid schoolId, Guid runId, CancellationToken _) =>
                    VisibleInvocations(schoolId).Where(i => i.RunId == runId && !i.IsFinished).Take(MaxRows).ToArray()
            );
        ToolInvocations
            .Setup(r => r.Add(It.IsAny<ToolInvocation>()))
            .Callback((ToolInvocation row) => Table<ToolInvocation>().Add(row));
    }

    private void SetUpConfirmations()
    {
        Confirmations
            .Setup(r => r.FindAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(
                (Guid schoolId, Guid invocationId, CancellationToken _) =>
                    Visible<ActionConfirmation>(c => c.ConversationId)
                        .SingleOrDefault(c => c.SchoolId == schoolId && c.InvocationId == invocationId)
            );
        Confirmations
            .Setup(r => r.Add(It.IsAny<ActionConfirmation>()))
            .Callback((ActionConfirmation row) => Table<ActionConfirmation>().Add(row));
    }

    /// <summary>The three database functions read the committed rows of every person, as they do in the real database.</summary>
    private void SetUpAudit()
    {
        Audit
            .Setup(r =>
                r.ListAsync(It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<AuditFilter?>(), It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(
                (Guid schoolId, int limit, AuditFilter? filter, CancellationToken _) =>
                    AuditPage(schoolId, limit, filter)
            );
        Audit
            .Setup(r => r.FindConfirmationAsync(It.IsAny<ConfirmationClaim>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ConfirmationClaim query, CancellationToken _) => Evidence(query));
        Audit
            .Setup(r =>
                r.ListPendingExecutionsAsync(It.IsAny<DateTimeOffset>(), It.IsAny<int>(), It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(
                (DateTimeOffset before, int limit, CancellationToken _) =>
                    Rows<ToolInvocation>()
                        .Where(t =>
                            t.Status == InvocationStatus.Unknown
                            || t.Status == InvocationStatus.Executing && t.StartedAt <= before
                        )
                        .Select(t => new ExecutionLocation(
                            t.SchoolId,
                            Rows<Conversation>().Single(c => c.Id == t.ConversationId).OwnerUserId,
                            t.Id
                        ))
                        .Take(limit)
                        .ToArray()
            );
    }

    private IReadOnlyList<AuditEntryDto> AuditPage(Guid schoolId, int limit, AuditFilter? filter)
    {
        return Rows<ToolInvocation>()
            .Where(i =>
                i.SchoolId == schoolId
                && i.Effect == ToolEffect.Write
                && (
                    filter?.Before is null
                    || i.CreatedAt < filter.Before
                    || filter.BeforeOperationId is Guid last
                        && i.CreatedAt == filter.Before
                        && i.OperationId.CompareTo(last) < 0
                )
                && (filter?.Outcome is null || i.Status.ToString() == filter.Outcome)
                && (filter?.Tool is null || i.ToolName == filter.Tool)
                && (filter?.OperationId is null || i.OperationId == filter.OperationId)
            )
            .OrderByDescending(i => i.CreatedAt)
            .Take(limit)
            .Select(i =>
            {
                var confirmation = Rows<ActionConfirmation>()
                    .SingleOrDefault(c =>
                        c.SchoolId == i.SchoolId && c.ConversationId == i.ConversationId && c.InvocationId == i.Id
                    );
                var owner = Rows<Conversation>()
                    .Single(c => c.SchoolId == i.SchoolId && c.Id == i.ConversationId)
                    .OwnerUserId;
                return new AuditEntryDto(
                    i.OperationId,
                    i.ToolName,
                    i.Status.ToString(),
                    confirmation?.ConfirmedAt ?? i.CreatedAt,
                    owner,
                    "MCP",
                    i.ActionDigest,
                    i.CreatedAt,
                    confirmation?.ConfirmedByUserId,
                    confirmation?.ConfirmedAt,
                    i.ErrorCode
                );
            })
            .ToArray();
    }

    private ConfirmationEvidenceDto Evidence(ConfirmationClaim query)
    {
        var invocation = Rows<ToolInvocation>()
            .SingleOrDefault(i =>
                i.SchoolId == query.SchoolId
                && i.ConversationId == query.SessionId
                && i.Id == query.PreviewId
                && i.OperationId == query.OperationId
                && i.ActionDigest == query.ArgumentsFingerprint
                && i.Status == InvocationStatus.Confirmed
            );
        var confirmation = Rows<ActionConfirmation>()
            .SingleOrDefault(c =>
                c.SchoolId == query.SchoolId && c.ConversationId == query.SessionId && c.InvocationId == query.PreviewId
            );
        var identity = invocation is null ? Guid.Empty : PreviewDocuments.ActorIdentityId(invocation);
        return invocation is not null && confirmation is not null && identity == query.IdentityId
            ? new ConfirmationEvidenceDto(true, false, confirmation.ConfirmedAt, invocation.ExpiresAt)
            : new(false);
    }
}

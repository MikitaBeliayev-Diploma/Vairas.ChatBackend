namespace Vairas.ChatBackend.Business.Tests.Infrastructure;

/// <summary>
/// The owner of lessons as a test sets it up, behind a mock of <see cref="ILessonActionDispatcher"/>: it commits a
/// confirmed action, can lose the reply or fail before committing, and answers what became of an action later.
/// </summary>
public sealed class LessonDispatcherFixture
{
    private readonly Mock<ILessonActionDispatcher> mock = new();

    public LessonDispatcherFixture()
    {
        mock.Setup(d => d.ExecuteAsync(It.IsAny<LessonAction>(), It.IsAny<ChatActor>(), It.IsAny<CancellationToken>()))
            .Returns((LessonAction action, ChatActor _, CancellationToken _) => ExecuteAsync(action));
        mock.Setup(d => d.ResolveAsync(It.IsAny<LessonAction>(), It.IsAny<CancellationToken>()))
            .Returns((LessonAction action, CancellationToken _) => Resolve(action));
    }

    /// <summary>The mocked dispatcher, as the business layer receives it.</summary>
    public ILessonActionDispatcher Object
    {
        get { return mock.Object; }
    }

    public int Dispatches { get; private set; }

    public int Recoveries { get; private set; }

    /// <summary>The action is committed, but the reply never arrives.</summary>
    public bool LoseResponse { get; set; }

    /// <summary>The call fails before anything is committed.</summary>
    public bool ThrowBeforeCommit { get; set; }

    /// <summary>The last action the dispatcher was asked to carry out.</summary>
    public LessonAction? Action { get; private set; }

    /// <summary>What the test checks at the moment the action reaches the owner.</summary>
    public Func<LessonAction, Task>? Check { get; set; }

    public LessonActionReceipt? Receipt { get; private set; }

    private async Task<LessonActionReceipt> ExecuteAsync(LessonAction action)
    {
        Dispatches++;
        Action = action;
        if (Check is not null)
        {
            await Check(action);
        }

        if (ThrowBeforeCommit)
        {
            throw new HttpRequestException();
        }

        Receipt = new(
            action.Binding.OperationId,
            "Committed",
            Guid.NewGuid(),
            1,
            "COMMITTED",
            action.Binding.Kind == "Booking" ? 201 : 200
        );
        if (LoseResponse)
        {
            throw new HttpRequestException();
        }

        return Receipt;
    }

    private Task<LessonActionReceipt> Resolve(LessonAction action)
    {
        Recoveries++;
        return Task.FromResult(
            Receipt ?? new(action.Binding.OperationId, "Rejected", Code: "NOT_EXECUTED", HttpStatus: 409)
        );
    }
}

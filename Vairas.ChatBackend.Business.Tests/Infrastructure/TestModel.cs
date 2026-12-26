namespace Vairas.ChatBackend.Business.Tests.Infrastructure;

/// <summary>
/// The language model as a test scripts it, behind a mock of <see cref="IModelAdapter"/>: the turns it answers with,
/// in order, and every prompt it was given.
/// </summary>
public sealed class TestModel
{
    private readonly Mock<IModelAdapter> mock = new();

    public TestModel()
    {
        mock.SetupGet(m => m.Enabled).Returns(() => Enabled);
        mock.SetupGet(m => m.PromptVersion).Returns(() => PromptVersion);
        mock.Setup(m =>
                m.GenerateAsync(
                    It.IsAny<ModelDeployment>(),
                    It.IsAny<IReadOnlyList<ModelMessage>>(),
                    It.IsAny<IReadOnlyList<ToolDefinition>>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(
                (
                    ModelDeployment _,
                    IReadOnlyList<ModelMessage> messages,
                    IReadOnlyList<ToolDefinition> _,
                    CancellationToken ct
                ) => GenerateAsync(messages, ct)
            );
    }

    /// <summary>The mocked model, as the business layer receives it.</summary>
    public IModelAdapter Object
    {
        get { return mock.Object; }
    }

    public bool Enabled { get; set; } = true;

    public string PromptVersion { get; set; } = "chat-prompt/1";

    public int Calls { get; private set; }

    public List<IReadOnlyList<ModelMessage>> Prompts { get; } = [];

    public Queue<ModelTurn> Turns { get; } = new();

    public Func<CancellationToken, Task>? BeforeResponse { get; set; }

    private async Task<ModelTurn> GenerateAsync(IReadOnlyList<ModelMessage> messages, CancellationToken ct)
    {
        Calls++;
        Prompts.Add(messages.ToArray());
        if (BeforeResponse is not null)
        {
            await BeforeResponse(ct);
        }

        return Turns.Count > 0
            ? Turns.Dequeue()
            : new("Synthetic assistant response; no business action executed.", [], 5, 6);
    }
}

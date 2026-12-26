namespace Vairas.ChatBackend.Business.Tests.Infrastructure;

/// <summary>
/// The services that own school data, as a test sets them up, behind a mock of <see cref="IChatOwners"/>: who the
/// signed-in person is, what they may do in the school, and what a read or a preview answers or refuses with.
/// </summary>
public sealed class TestOwners
{
    private readonly TimeProvider clock;
    private readonly Mock<IChatOwners> mock = new();

    public TestOwners(TimeProvider clock)
    {
        this.clock = clock;
        mock.Setup(o => o.ReadmitAsync(It.IsAny<ChatActor>(), It.IsAny<CancellationToken>()))
            .Returns((ChatActor actor, CancellationToken _) => Readmit(actor));
        mock.Setup(o => o.AccessAsync(It.IsAny<Guid>(), It.IsAny<ChatActor>(), It.IsAny<CancellationToken>()))
            .Returns((Guid school, ChatActor actor, CancellationToken _) => Access(school, actor));
        mock.Setup(o =>
                o.ReadToolAsync(
                    It.IsAny<string>(),
                    It.IsAny<JsonElement>(),
                    It.IsAny<Guid>(),
                    It.IsAny<ChatActor>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(
                (string name, JsonElement arguments, Guid school, ChatActor _, CancellationToken _) =>
                    Read(name, arguments, school)
            );
        mock.Setup(o =>
                o.PreviewAsync(
                    It.IsAny<string>(),
                    It.IsAny<JsonElement>(),
                    It.IsAny<Guid>(),
                    It.IsAny<ChatActor>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(
                (string name, JsonElement arguments, Guid school, ChatActor _, CancellationToken _) =>
                    Preview(name, arguments, school)
            );
    }

    /// <summary>The mocked owners, as the business layer receives them.</summary>
    public IChatOwners Object
    {
        get { return mock.Object; }
    }

    public Dictionary<Guid, Guid> Bindings { get; } = [];

    public bool Active { get; set; } = true;

    public bool Allowed { get; set; } = true;

    public bool CanAudit { get; set; } = true;

    public string Stamp { get; set; } = new('a', 64);

    public int Revision { get; set; } = 1;

    public bool Fail { get; set; }

    public int Reads { get; private set; }

    public VairasBaseException? PreviewRefusal { get; set; }

    public Action? PreviewHook { get; set; }

    public VairasBaseException? ReadRefusal { get; set; }

    /// <summary>What an owner returns for a read; the fixed synthetic facts when not set.</summary>
    public JsonElement? ReadResult { get; set; }

    /// <summary>The arguments each owner call received, in order.</summary>
    public List<(string Tool, JsonElement Arguments)> Received { get; } = [];

    private Task<ChatActor> Readmit(ChatActor actor)
    {
        if (Fail)
        {
            throw new ServiceUnavailableException(FailureReasons.DependencyUnavailable);
        }

        if (!Active)
        {
            throw new UnauthorizedException(FailureReasons.SessionInvalid);
        }

        return Task.FromResult(
            actor with
            {
                UserId =
                    actor.UserId == Guid.Empty
                        ? Bindings.GetValueOrDefault(actor.IdentityId, actor.IdentityId)
                        : actor.UserId,
                ValidUntil = clock.GetUtcNow().AddSeconds(30),
            }
        );
    }

    private Task<SchoolAccess> Access(Guid school, ChatActor actor)
    {
        return Task.FromResult(
            new SchoolAccess(school, actor.UserId, Allowed, CanAudit, Stamp, clock.GetUtcNow().AddSeconds(30))
        );
    }

    private Task<JsonElement> Read(string name, JsonElement arguments, Guid school)
    {
        Reads++;
        Received.Add((name, arguments));
        if (ReadRefusal is not null)
        {
            throw ReadRefusal;
        }

        return Task.FromResult(
            ReadResult
                ?? Wire.Element(
                    new
                    {
                        source = "owner",
                        schoolId = school,
                        confirmedMinutes = (int?)null,
                        state = "Unverified",
                    }
                )
        );
    }

    private Task<OwnerPreview> Preview(string name, JsonElement arguments, Guid school)
    {
        PreviewHook?.Invoke();
        Received.Add((name, arguments));
        if (PreviewRefusal is not null)
        {
            throw PreviewRefusal;
        }

        var args = JsonNode.Parse(arguments.GetRawText())!.AsObject();
        args["schoolId"] = school;
        return Task.FromResult(
            new OwnerPreview(
                "scheduling-preview/1",
                name == "preview_lesson_booking" ? "Booking" : "Rescheduling",
                Wire.Element(args),
                Wire.Element(new { revision = Revision }),
                Wire.Element(new { schoolId = school, notice = "Synthetic owner preview" })
            )
        );
    }
}

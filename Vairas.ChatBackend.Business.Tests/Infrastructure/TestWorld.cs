namespace Vairas.ChatBackend.Business.Tests.Infrastructure;

/// <summary>
/// Everything the business layer reaches outside itself, as one test sees it: the clock, the rows, the owners of
/// school data, the model and the settings, with one school and one signed-in person.
/// </summary>
public sealed class TestWorld
{
    public TestWorld()
    {
        Owners = new(Clock);
        Owners.Bindings[Actor.IdentityId] = Actor.UserId;
        Service = ChatServices.Create(services =>
        {
            Database.Register(services);
            Register(services);
        });
    }

    /// <summary>The clock of the test. It starts at the present moment and moves only when the test moves it.</summary>
    public FakeTimeProvider Clock { get; } = new(DateTimeOffset.UtcNow);

    public TestDatabase Database { get; } = new();

    public TestOwners Owners { get; }

    public TestModel Model { get; } = new();

    public IChatSettings Settings { get; } = SettingsWith(new ChatOptions());

    public Guid School { get; } = Guid.NewGuid();

    public ChatActor Actor { get; } =
        new(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "synthetic-bearer-not-for-persistence",
            DateTimeOffset.MinValue
        );

    public ChatServices Service { get; }

    /// <summary>The services of this world with a dispatcher that carries confirmed actions out.</summary>
    public ChatServices WithDispatcher(LessonDispatcherFixture dispatcher)
    {
        return ChatServices.Create(services =>
        {
            Database.Register(services);
            Register(services, dispatcher);
        });
    }

    /// <summary>Puts the doubles of this world in place of everything the business layer reaches outside itself.</summary>
    public void Register(IServiceCollection services, LessonDispatcherFixture? dispatcher = null)
    {
        services.AddSingleton(Owners.Object);
        services.AddSingleton(Model.Object);
        services.AddSingleton(Settings);
        services.AddSingleton<TimeProvider>(Clock);
        if (dispatcher is not null)
        {
            services.AddSingleton(dispatcher.Object);
        }
    }

    public Task<SessionDto> Session()
    {
        return Service.Conversations.CreateAsync(new(School), Guid.NewGuid(), Actor, default);
    }

    public JsonElement Booking()
    {
        return Wire.Element(
            new
            {
                schoolId = School,
                branchId = Guid.NewGuid(),
                enrollmentId = Guid.NewGuid(),
                studentId = Guid.NewGuid(),
                teacherId = Guid.NewGuid(),
                vehicleId = Guid.NewGuid(),
                category = "B",
                startsAt = Clock.GetUtcNow().AddDays(1),
                endsAt = Clock.GetUtcNow().AddDays(1).AddMinutes(45),
            }
        );
    }

    public async Task<(SessionDto Session, PreviewDto Preview)> Preview()
    {
        var session = await Session();
        Model.Turns.Enqueue(new(null, [new("call", "preview_lesson_booking", Booking())]));
        var reply = await Service.Messages.SendAsync(
            School,
            session.SessionId,
            new("Prepare a synthetic booking"),
            Guid.NewGuid(),
            Actor,
            default
        );
        return (session, await Service.Previews.GetAsync(School, reply.PreviewId!.Value, Actor, default));
    }

    private static IChatSettings SettingsWith(ChatOptions options)
    {
        return Mock.Of<IChatSettings>(settings => settings.Current == options);
    }
}

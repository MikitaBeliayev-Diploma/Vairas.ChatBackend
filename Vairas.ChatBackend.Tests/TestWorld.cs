using System.Linq.Expressions;
using System.Text.Json;
using System.Text.Json.Nodes;
using Vairas.ChatBackend.Business;

namespace Vairas.ChatBackend.Tests;

public sealed class TestWorld
{
    public TestClock Clock { get; } = new();
    public TestDatabase Database { get; } = new();
    public TestOwners Owners { get; }
    public TestModel Model { get; } = new();
    public TestSettings Settings { get; } = new();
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

    public TestWorld(ILessonActionDispatcher? dispatcher = null)
    {
        Owners = new(Clock);
        Owners.Bindings[Actor.IdentityId] = Actor.UserId;
        Service = ChatServices.Create(services =>
        {
            Database.Register(services);
            Register(services, dispatcher);
        });
    }

    /// <summary>The services of this world with a dispatcher that carries confirmed actions out.</summary>
    public ChatServices WithDispatcher(ILessonActionDispatcher dispatcher)
    {
        return ChatServices.Create(services =>
        {
            Database.Register(services);
            Register(services, dispatcher);
        });
    }

    /// <summary>Puts the doubles of this world in place of everything the business layer reaches outside itself.</summary>
    public void Register(IServiceCollection services, ILessonActionDispatcher? dispatcher = null)
    {
        services.AddSingleton<IChatOwners>(Owners);
        services.AddSingleton<IModelAdapter>(Model);
        services.AddSingleton<IChatSettings>(Settings);
        services.AddSingleton<TimeProvider>(Clock);
        if (dispatcher is not null)
        {
            services.AddSingleton(dispatcher);
        }
    }

    public Task<SessionResponse> Session() =>
        Service.Conversations.CreateAsync(new(School), Guid.NewGuid(), Actor, default);

    public JsonElement Booking() =>
        Wire.Element(
            new
            {
                schoolId = School,
                branchId = Guid.NewGuid(),
                enrollmentId = Guid.NewGuid(),
                studentId = Guid.NewGuid(),
                teacherId = Guid.NewGuid(),
                vehicleId = Guid.NewGuid(),
                category = "B",
                startsAt = Clock.Now.AddDays(1),
                endsAt = Clock.Now.AddDays(1).AddMinutes(45),
            }
        );

    public async Task<(SessionResponse Session, PreviewResponse Preview)> Preview()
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
}

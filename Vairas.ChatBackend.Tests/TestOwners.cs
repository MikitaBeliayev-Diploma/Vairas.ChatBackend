using System.Linq.Expressions;
using System.Text.Json;
using System.Text.Json.Nodes;
using Vairas.ChatBackend.Business;
using Vairas.ChatBackend.Domain;

namespace Vairas.ChatBackend.Tests;

public sealed class TestOwners(TestClock clock) : IChatOwners
{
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

    public Task<ChatActor> ReadmitAsync(ChatActor actor, CancellationToken ct)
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

    public Task<SchoolAccess> AccessAsync(Guid school, ChatActor actor, CancellationToken ct) =>
        Task.FromResult(
            new SchoolAccess(school, actor.UserId, Allowed, CanAudit, Stamp, clock.GetUtcNow().AddSeconds(30))
        );

    public Task<JsonElement> ReadToolAsync(
        string name,
        JsonElement arguments,
        Guid school,
        ChatActor actor,
        CancellationToken ct
    )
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

    public Task<OwnerPreview> PreviewAsync(
        string name,
        JsonElement arguments,
        Guid school,
        ChatActor actor,
        CancellationToken ct
    )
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

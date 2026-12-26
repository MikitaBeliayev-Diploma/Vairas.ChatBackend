namespace Vairas.ChatBackend.Integrations;

/// <summary>
/// Asks the services that own the data: Authentication whether the session is still open, the gateway who the
/// user is, School Management what the user may do in a school, and the tool server for everything the assistant
/// reads or prepares.
/// </summary>
public sealed class ChatOwners(OwnerTransport transport, DependencyOptions options, TimeProvider clock, IMcpTools tools)
    : IChatOwners
{
    public async Task<ChatActor> ReadmitAsync(ChatActor actor, CancellationToken ct)
    {
        var start = clock.GetUtcNow();
        var sessionValidUntil = await RequireOpenSessionAsync(actor, ct);
        var userId = await RequireActiveProfileAsync(actor, ct);
        var trustedUntil = start.AddSeconds(IntegrationConstants.ActorTrustSeconds);
        return actor with
        {
            UserId = userId,
            ValidUntil = StoredTime.Truncate(sessionValidUntil < trustedUntil ? sessionValidUntil : trustedUntil),
        };
    }

    private async Task<DateTimeOffset> RequireOpenSessionAsync(ChatActor actor, CancellationToken ct)
    {
        var session = await transport.SendAsync(
            options.AuthBaseUrl,
            IntegrationConstants.SessionValidationPath,
            HttpMethod.Post,
            new { identityId = actor.IdentityId, sessionId = actor.SessionId },
            null,
            ct
        );
        if (
            session.GetProperty("identityId").GetGuid() != actor.IdentityId
            || session.GetProperty("sessionId").GetGuid() != actor.SessionId
        )
        {
            throw new ServiceUnavailableException(FailureReasons.IdentityBindingInvalid);
        }

        if (!session.GetProperty("active").GetBoolean())
        {
            throw new UnauthorizedException(FailureReasons.SessionInvalid);
        }

        var validUntil = session.GetProperty("validUntil").GetDateTimeOffset();
        ChatAdmission.RequireFresh(validUntil, clock.GetUtcNow());
        return validUntil;
    }

    /// <summary>Reads the profile with the token of the user, so the gateway answers for that user and nobody else.</summary>
    private async Task<Guid> RequireActiveProfileAsync(ChatActor actor, CancellationToken ct)
    {
        var profile = await transport.SendAsync(
            options.BusinessApiBaseUrl,
            IntegrationConstants.SelfProfilePath,
            HttpMethod.Get,
            null,
            actor.UserBearer,
            ct,
            concealForbidden: false
        );
        var userId = profile.GetProperty("userId").GetGuid();
        if (userId == Guid.Empty || actor.UserId != Guid.Empty && actor.UserId != userId)
        {
            throw new ServiceUnavailableException(FailureReasons.IdentityBindingInvalid);
        }

        if (profile.GetProperty("status").GetString() != IntegrationConstants.ActiveUserStatus)
        {
            throw new ForbiddenException(FailureReasons.ProfileInactive);
        }

        return userId;
    }

    public async Task<SchoolAccess> AccessAsync(Guid school, ChatActor actor, CancellationToken ct)
    {
        var result = await transport.SendAsync(
            options.SchoolBaseUrl,
            IntegrationConstants.AssistantAccessPath,
            HttpMethod.Post,
            new { schoolId = school, actorUserId = actor.UserId },
            null,
            ct
        );
        return result.Deserialize<SchoolAccess>(Wire.Json)
            ?? throw new ServiceUnavailableException(FailureReasons.OwnerResponseInvalid);
    }

    public Task<JsonElement> ReadToolAsync(
        string name,
        JsonElement arguments,
        Guid school,
        ChatActor actor,
        CancellationToken ct
    )
    {
        return tools.CallAsync(name, arguments, school, actor, ct);
    }

    public async Task<OwnerPreview> PreviewAsync(
        string name,
        JsonElement arguments,
        Guid school,
        ChatActor actor,
        CancellationToken ct
    )
    {
        var result = await tools.CallAsync(name, arguments, school, actor, ct);
        if (result.GetProperty("arguments").GetProperty("schoolId").GetGuid() != school)
        {
            throw new ServiceUnavailableException(FailureReasons.OwnerPreviewInvalid);
        }

        return result.Deserialize<OwnerPreview>(Wire.Json)
            ?? throw new ServiceUnavailableException(FailureReasons.OwnerPreviewInvalid);
    }
}

namespace Vairas.ChatBackend.Controllers;

/// <summary>
/// Common HTTP-level contract of the controllers: binding-source inference, an automatic 400 for a request that
/// cannot be read, JSON answers, and the caller taken from the access token.
/// </summary>
[ApiController]
[Produces(MediaTypeNames.Application.Json)]
public abstract class VairasApiBaseController : ControllerBase
{
    /// <summary>
    /// The caller as the access token names them. The profile and the moment until which the session was checked
    /// are filled in when the services admit the caller to a school.
    /// </summary>
    protected ChatActor GetActor()
    {
        var header = Request.Headers.Authorization.ToString();
        if (!header.StartsWith(SecurityConstants.BearerPrefix, StringComparison.OrdinalIgnoreCase))
        {
            throw new UnauthorizedException(FailureReasons.AuthenticationRequired);
        }

        return new(
            Guid.Parse(User.FindFirstValue(SecurityConstants.SubjectClaim)!),
            Guid.Parse(User.FindFirstValue(SecurityConstants.SessionClaim)!),
            Guid.Empty,
            header[SecurityConstants.BearerPrefix.Length..],
            DateTimeOffset.MinValue
        );
    }
}

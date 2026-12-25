using System.Text.Json;
using Vairas.ChatBackend.Business.Security.ConfirmedActions;
using Vairas.ChatBackend.Domain;

namespace Vairas.ChatBackend.Business;

public sealed record ExecutionLocation(Guid SchoolId, Guid UserId, Guid PreviewId);

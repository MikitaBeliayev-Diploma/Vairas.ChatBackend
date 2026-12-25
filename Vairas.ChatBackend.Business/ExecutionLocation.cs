using System.Text.Json;
using Vairas.ChatBackend.Domain;
using Vairas.ChatBackend.Business.Security.ConfirmedActions;
namespace Vairas.ChatBackend.Business;

public sealed record ExecutionLocation(Guid SchoolId, Guid UserId, Guid PreviewId);

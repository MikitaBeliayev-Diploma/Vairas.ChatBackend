using Microsoft.Extensions.DependencyInjection;
using Vairas.ChatBackend.Business;
using Vairas.ChatBackend.Business.Interfaces;

namespace Vairas.ChatBackend.Tests;

/// <summary>The services of the business layer as a test calls them.</summary>
public sealed record ChatServices(
    IConversationService Conversations,
    IMessageService Messages,
    IActionPreviewService Previews,
    ILessonExecutionService Executions,
    IAuditService Audit
)
{
    /// <summary>
    /// Builds the business layer on the given registrations. Every call gets a dependency scope of its own, as every
    /// HTTP request does, so calls a test makes at the same time do not share a database context.
    /// </summary>
    public static ChatServices Create(Action<IServiceCollection> register)
    {
        var services = new ServiceCollection();
        services.AddBusiness();
        register(services);
        var provider = services.BuildServiceProvider();
        return new(
            ScopedCall<IConversationService>.To(provider),
            ScopedCall<IMessageService>.To(provider),
            ScopedCall<IActionPreviewService>.To(provider),
            ScopedCall<ILessonExecutionService>.To(provider),
            ScopedCall<IAuditService>.To(provider)
        );
    }
}

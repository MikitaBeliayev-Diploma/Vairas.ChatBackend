namespace Vairas.ChatBackend.Business;

public static class DependencyInjection
{
    public static IServiceCollection AddBusiness(this IServiceCollection services)
    {
        services.AddScoped<IChatAdmission, ChatAdmission>();
        services.AddScoped<IConversationLifecycle, ConversationLifecycle>();
        services.AddScoped<IAssistantRunGuard, AssistantRunGuard>();
        services.AddScoped<IPreparedActionRegistry, PreparedActionRegistry>();
        services.AddScoped<IReadToolRunner, ReadToolRunner>();
        services.AddScoped<IAssistantRunProcessor, AssistantRunProcessor>();
        services.AddScoped<IConversationService, ConversationService>();
        services.AddScoped<IMessageService, MessageService>();
        services.AddScoped<IActionPreviewService, ActionPreviewService>();
        services.AddScoped<ILessonExecutionService, LessonExecutionService>();
        services.AddScoped<IAuditService, AuditService>();
        return services;
    }
}

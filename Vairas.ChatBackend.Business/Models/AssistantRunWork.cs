namespace Vairas.ChatBackend.Business.Models;

/// <summary>A run that was just started and what the model needs to answer it.</summary>
/// <param name="History">The earlier messages of the person followed by the new one; tool calls are appended to it.</param>
public sealed record AssistantRunWork(
    RunScope Scope,
    ModelDeployment Deployment,
    List<ModelMessage> History,
    string RequestText
);

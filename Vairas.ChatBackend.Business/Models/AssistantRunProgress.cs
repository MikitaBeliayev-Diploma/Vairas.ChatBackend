namespace Vairas.ChatBackend.Business.Models;

/// <summary>What has happened so far while a run is answered.</summary>
public sealed class AssistantRunProgress(ChatActor actor)
{
    /// <summary>The caller as last admitted; every tool call is made in this name.</summary>
    public ChatActor Actor { get; set; } = actor;

    /// <summary>Tool calls the model asked for, refused ones included.</summary>
    public int Calls { get; set; }

    /// <summary>The number of the last stored tool call.</summary>
    public int ToolSequence { get; set; }

    /// <summary>One answer prepares at most one action.</summary>
    public bool PreviewCreated { get; set; }

    public TokenUsage Tokens { get; } = new();
}

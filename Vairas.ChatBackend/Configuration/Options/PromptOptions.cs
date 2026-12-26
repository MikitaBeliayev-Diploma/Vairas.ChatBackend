namespace Vairas.ChatBackend.Configuration.Options;

/// <summary>Bound from "Prompt": where the prompt templates are and which version the runs record.</summary>
public sealed class PromptOptions
{
    /// <summary>Directory with the templates; relative paths are resolved against the application directory.</summary>
    public string Directory { get; set; } = "Prompts";

    /// <summary>Recorded as <c>assistant_run.prompt_version</c>. Change it whenever the text changes.</summary>
    public string Version { get; set; } = "chat-prompt/4";
}

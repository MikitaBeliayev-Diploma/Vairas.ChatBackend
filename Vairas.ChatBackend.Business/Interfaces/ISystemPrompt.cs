namespace Vairas.ChatBackend.Business.Interfaces;

/// <summary>The versioned system prompt the assistant runs with. Its text lives in files, not in code.</summary>
public interface ISystemPrompt
{
    /// <summary>Version recorded with every assistant run, e.g. <c>chat-prompt/2</c>.</summary>
    string Version { get; }

    /// <summary>The system message for a model call made at <paramref name="now"/>; it states that moment on the school's wall clock.</summary>
    string Compose(DateTimeOffset now);
}

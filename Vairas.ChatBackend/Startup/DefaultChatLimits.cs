namespace Vairas.ChatBackend.Startup;

/// <summary>The chat limits a command run outside the host works with: the defaults, which never change.</summary>
internal sealed class DefaultChatLimits : IOptionsMonitor<ChatOptions>
{
    public ChatOptions CurrentValue { get; } = new();

    public ChatOptions Get(string? name)
    {
        return CurrentValue;
    }

    public IDisposable? OnChange(Action<ChatOptions, string?> listener)
    {
        return null;
    }
}

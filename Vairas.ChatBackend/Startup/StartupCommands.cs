namespace Vairas.ChatBackend.Startup;

/// <summary>Operator commands that run instead of the web host.</summary>
public static class StartupCommands
{
    private const string ProbeModelCommand = "--probe-model";
    private const string InitializeCommand = "--initialize";

    public static async Task<bool> TryRunAsync(string[] args)
    {
        if (args.Contains(ProbeModelCommand, StringComparer.Ordinal))
        {
            await SyntheticModelProbe.RunAsync();
            return true;
        }

        if (args.Contains(InitializeCommand, StringComparer.Ordinal))
        {
            await DatabaseProvisioning.InitializeAsync(args);
            return true;
        }

        return false;
    }
}

namespace Vairas.ChatBackend.Integrations;

/// <summary>The JSON schema of what each tool returns, read from the file built into the assembly.</summary>
public static class OutputContracts
{
    private const string ResourceName = "Vairas.ChatBackend.Contracts.tool-outputs.json";

    private static readonly Dictionary<string, JsonElement> Schemas = Load();

    private static readonly Dictionary<string, JsonSchema> Validators = Schemas.ToDictionary(
        p => p.Key,
        p => JsonSchema.Build(p.Value)
    );

    private static Dictionary<string, JsonElement> Load()
    {
        using var stream = typeof(OutputContracts).Assembly.GetManifestResourceStream(ResourceName)!;
        return JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(stream)!;
    }

    public static JsonElement Schema(string name)
    {
        return Schemas[name];
    }

    public static bool Valid(string name, JsonElement value)
    {
        return Validators[name].Evaluate(value).IsValid;
    }
}

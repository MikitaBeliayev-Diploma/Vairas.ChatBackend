namespace Vairas.ChatBackend.Integrations;

/// <summary>Describes a tool to the model: its name, what it is for and the JSON schema of its arguments.</summary>
internal sealed class ToolDeclaration(ToolDefinition definition) : AIFunctionDeclaration
{
    public override string Name => definition.Name;

    public override string Description => definition.Description;

    public override JsonElement JsonSchema => definition.Schema;
}

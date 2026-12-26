namespace Vairas.ChatBackend.Tests.Integrations;

[Category("Unit")]
public sealed class McpToolsTests
{
    [Test]
    public async Task Disabled_MCP_has_no_direct_REST_fallback_and_SDK_envelopes_are_bounded()
    {
        using var handler = new WireHandler(_ => Task.FromResult(WireHandler.Reply(new string('x', 524289))));
        using var client = new HttpClient(handler);
        var tools = new McpTools(client, new DelegationClient(client, new()), new(), new HttpContextAccessor());
        var actor = new ChatActor(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "synthetic-user",
            DateTimeOffset.UtcNow.AddSeconds(30)
        );
        var disabled = await Expect.ThrowsBusinessAsync(() =>
            tools.CallAsync("get_my_enrollments", Wire.Element(new { }), Guid.NewGuid(), actor, default)
        );
        Assert.That(disabled.Reason.Code, Is.EqualTo("MCP_DISABLED"));
        Assert.That(handler.Count, Is.EqualTo(0));
        using var limited = new HttpClient(new McpResponseLimit { InnerHandler = handler });
        var oversized = await Expect.ThrowsBusinessAsync(() => limited.GetAsync("https://localhost:7900/mcp"));
        Assert.That(oversized.Reason.Code, Is.EqualTo("MCP_RESPONSE_TOO_LARGE"));
    }
}

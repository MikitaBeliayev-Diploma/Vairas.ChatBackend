namespace Vairas.ChatBackend.Tests.Integrations;

[Category("Unit")]
public sealed class WorkloadTokensTests
{
    [Test]
    public async Task OAuth_uses_wire_names_and_caches_only_a_complete_scoped_token()
    {
        using var handler = new WireHandler(async request =>
        {
            var form = await request.Content!.ReadAsStringAsync();
            Assert.That(form, Does.Contain("grant_type=client_credentials"));
            Assert.That(form, Does.Contain("client_secret=synthetic-secret"));
            return WireHandler.Reply(
                "{\"access_token\":\"synthetic-scoped-token\",\"token_type\":\"Bearer\",\"expires_in\":900,\"scope\":\"identity.validate school.assistant.read\"}"
            );
        });
        using var client = new HttpClient(handler);
        using var tokens = new WorkloadTokens(
            Mock.Of<IHttpClientFactory>(factory => factory.CreateClient(It.IsAny<string>()) == client),
            new() { ClientSecret = "synthetic-secret" },
            TimeProvider.System
        );
        Assert.That(await tokens.GetAsync(default), Is.EqualTo("synthetic-scoped-token"));
        Assert.That(await tokens.GetAsync(default), Is.EqualTo("synthetic-scoped-token"));
        Assert.That(handler.Count, Is.EqualTo(1));
    }
}

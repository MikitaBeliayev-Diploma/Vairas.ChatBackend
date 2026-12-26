namespace Vairas.ChatBackend.Tests.Integrations;

[Category("Unit")]
public sealed class OwnerTransportTests
{
    /// <summary>The workload tokens of the service, always the same synthetic token.</summary>
    private static IWorkloadTokens WorkloadTokens()
    {
        return Mock.Of<IWorkloadTokens>(tokens =>
            tokens.GetAsync(It.IsAny<CancellationToken>()) == Task.FromResult("synthetic-workload-token")
        );
    }

    [Test]
    public async Task Owner_transport_preserves_bearer_and_correlation_and_never_follows_business_mutations()
    {
        var requests = new List<string>();
        var school = Guid.NewGuid();
        using var handler = new WireHandler(request =>
        {
            requests.Add(request.RequestUri!.PathAndQuery);
            Assert.That(request.Headers.Authorization!.Parameter, Is.EqualTo("synthetic-user"));
            Assert.That(request.Headers.GetValues("X-Correlation-ID").Single(), Is.EqualTo("synthetic-correlation"));
            return Task.FromResult(
                WireHandler.Reply(
                    JsonSerializer.Serialize(
                        new[]
                        {
                            new { schoolId = school, enrollmentId = Guid.NewGuid() },
                            new { schoolId = Guid.NewGuid(), enrollmentId = Guid.NewGuid() },
                        }
                    )
                )
            );
        });
        using var client = new HttpClient(handler);
        var context = new DefaultHttpContext();
        context.Items["CorrelationId"] = "synthetic-correlation";
        var transport = new OwnerTransport(client, WorkloadTokens(), new HttpContextAccessor { HttpContext = context });
        var tools = new McpTools(
            client,
            new DelegationClient(client, new()),
            new() { Enabled = false },
            new HttpContextAccessor { HttpContext = context }
        );
        var actor = new ChatActor(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "synthetic-user",
            DateTimeOffset.UtcNow.AddSeconds(30)
        );
        var result = await transport.SendAsync(
            "https://localhost:7000/",
            "api/v1/users/me/enrollments",
            HttpMethod.Get,
            null,
            actor.UserBearer,
            default
        );
        Assert.That(result.GetArrayLength(), Is.EqualTo(2));
        Assert.That(requests.Single(), Is.EqualTo("/api/v1/users/me/enrollments"));
        await Expect.ThrowsBusinessAsync(() =>
            tools.CallAsync("http_request", Wire.Element(new { }), school, actor, default)
        );
        Expect.Single(requests);
    }

    [TestCase(401, "SESSION_INVALID")]
    [TestCase(403, "RESOURCE_NOT_AVAILABLE")]
    [TestCase(404, "RESOURCE_NOT_AVAILABLE")]
    [TestCase(409, "OWNER_CONFLICT")]
    [TestCase(500, "DEPENDENCY_UNAVAILABLE")]
    public async Task Owner_errors_are_minimized_without_echoing_private_bodies(int status, string code)
    {
        using var handler = new WireHandler(_ =>
            Task.FromResult(WireHandler.Reply("{\"detail\":\"private-owner-detail\"}", (HttpStatusCode)status))
        );
        using var client = new HttpClient(handler);
        var transport = new OwnerTransport(client, WorkloadTokens(), new HttpContextAccessor());
        var error = await Expect.ThrowsBusinessAsync(() =>
            transport.SendAsync("https://localhost:7100", "safe", HttpMethod.Get, null, null, default)
        );
        Assert.That(error.Reason.Code, Is.EqualTo(code));
        Assert.That(error.Message, Does.Not.Contain("private-owner-detail"));
    }
}

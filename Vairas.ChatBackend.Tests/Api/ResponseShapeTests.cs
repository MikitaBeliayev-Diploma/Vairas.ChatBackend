namespace Vairas.ChatBackend.Tests.Api;

/// <summary>
/// What a caller gets when the request never reaches a service: the status, the problem format and the code. These
/// answers are produced by the HTTP layer itself, so they are pinned separately from the business rules.
/// </summary>
[Category("Integration")]
public sealed class ResponseShapeTests : IntegrationTestBase
{
    private const string Json = "application/json";

    private const string Sessions = "/api/v1/chat/sessions";

    [TestCase("missing-idempotency-key", 400, "VALIDATION_FAILED")]
    [TestCase("malformed-idempotency-key", 400, "VALIDATION_FAILED")]
    [TestCase("malformed-json", 400, "VALIDATION_FAILED")]
    [TestCase("empty-body", 400, "VALIDATION_FAILED")]
    [TestCase("json-null", 400, "VALIDATION_FAILED")]
    [TestCase("plain-text-body", 415, "HTTP_ERROR")]
    public async Task A_command_that_cannot_be_read_is_answered_with_a_problem_before_any_service_runs(
        string variant,
        int status,
        string code
    )
    {
        await using var factory = new ChatFactory(Database);
        using var client = factory.Client();
        using var request = new HttpRequestMessage(HttpMethod.Post, Sessions);
        request.Headers.Authorization = new("Bearer", factory.Token());
        var body = $"{{\"schoolId\":\"{factory.World.School}\"}}";
        request.Content = variant switch
        {
            "malformed-json" => new StringContent("{", Encoding.UTF8, Json),
            "empty-body" => new StringContent(string.Empty, Encoding.UTF8, Json),
            "json-null" => new StringContent("null", Encoding.UTF8, Json),
            "plain-text-body" => new StringContent(body, Encoding.UTF8, "text/plain"),
            _ => new StringContent(body, Encoding.UTF8, Json),
        };
        if (variant == "malformed-idempotency-key")
        {
            request.Headers.Add("Idempotency-Key", "not-a-guid");
        }
        else if (variant != "missing-idempotency-key")
        {
            request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        }

        using var response = await client.SendAsync(request);

        await AssertProblem(response, status, code);
        Assert.That(await factory.RowsAsync<Conversation>(), Is.Empty);
    }

    [TestCase("/api/v1/chat/sessions", 400, "VALIDATION_FAILED")]
    [TestCase("/api/v1/chat/sessions?schoolId=not-a-guid", 400, "VALIDATION_FAILED")]
    [TestCase("/api/v1/chat/sessions?schoolId={school}&limit=many", 400, "VALIDATION_FAILED")]
    [TestCase("/api/v1/chat/sessions?schoolId={school}&before=yesterday", 400, "VALIDATION_FAILED")]
    [TestCase("/api/v1/chat/sessions/not-a-guid?schoolId={school}", 404, "HTTP_ERROR")]
    [TestCase("/api/v1/chat/unknown", 404, "HTTP_ERROR")]
    public async Task A_read_with_an_unreadable_address_is_answered_with_a_problem(string path, int status, string code)
    {
        await using var factory = new ChatFactory(Database);
        using var client = factory.Client();
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            path.Replace("{school}", factory.World.School.ToString())
        );
        request.Headers.Authorization = new("Bearer", factory.Token());

        using var response = await client.SendAsync(request);

        await AssertProblem(response, status, code);
    }

    [Test]
    public async Task A_request_without_a_token_is_answered_with_a_problem()
    {
        await using var factory = new ChatFactory(Database);
        using var client = factory.Client();

        using var response = await client.GetAsync($"{Sessions}?schoolId={factory.World.School}");

        await AssertProblem(response, 401, "AUTHENTICATION_REQUIRED");
    }

    [TestCase("foreign-conversation", 404, "NOT_FOUND")]
    [TestCase("stale-revision", 409, "RESOURCE_CONFLICT")]
    [TestCase("empty-message", 400, "VALIDATION_FAILED")]
    [TestCase("model-switched-off", 503, "DEPENDENCY_UNAVAILABLE")]
    public async Task A_refusal_of_a_service_is_answered_with_the_code_of_its_kind_and_the_reason_as_the_title(
        string variant,
        int status,
        string code
    )
    {
        await using var factory = new ChatFactory(Database);
        using var client = factory.Client();
        var school = factory.World.School;
        var session = await Session(factory, client);
        var address = $"{Sessions}/{session}";
        using var request = variant switch
        {
            "foreign-conversation" => Command(
                HttpMethod.Get,
                $"{address}/messages?schoolId={school}",
                factory.Token(subject: Guid.NewGuid().ToString())
            ),
            "stale-revision" => Command(
                HttpMethod.Post,
                $"{address}/archive?schoolId={school}",
                factory.Token(),
                "{\"expectedRevision\":41}"
            ),
            "empty-message" => Command(
                HttpMethod.Post,
                $"{address}/messages?schoolId={school}",
                factory.Token(),
                "{\"text\":\"\"}"
            ),
            _ => Command(
                HttpMethod.Post,
                $"{address}/messages?schoolId={school}",
                factory.Token(),
                "{\"text\":\"Hello\"}"
            ),
        };
        if (variant == "model-switched-off")
        {
            factory.World.Model.Enabled = false;
        }

        using var response = await client.SendAsync(request);

        var title = await AssertProblem(response, status, code);
        var reason = variant switch
        {
            "foreign-conversation" => FailureReasons.ResourceNotAvailable,
            "stale-revision" => FailureReasons.RevisionConflict,
            "empty-message" => FailureReasons.MessageSizeInvalid,
            _ => FailureReasons.ModelDisabled,
        };
        Assert.That(title, Is.EqualTo(reason.Message));
    }

    [Test]
    public async Task A_refusal_of_a_service_names_the_code_of_its_reason_beside_the_code_of_its_kind()
    {
        await using var factory = new ChatFactory(Database);
        using var client = factory.Client();
        var school = factory.World.School;
        var session = await Session(factory, client);
        using var stale = Command(
            HttpMethod.Post,
            $"{Sessions}/{session}/archive?schoolId={school}",
            factory.Token(),
            "{\"expectedRevision\":41}"
        );
        using var unknown = Command(HttpMethod.Get, "/api/v1/chat/unknown", factory.Token());

        using var refused = await client.SendAsync(stale);
        using var missing = await client.SendAsync(unknown);

        using var refusal = JsonDocument.Parse(await refused.Content.ReadAsStringAsync());
        using var bare = JsonDocument.Parse(await missing.Content.ReadAsStringAsync());
        Assert.Multiple(() =>
        {
            Assert.That(refusal.RootElement.GetProperty("code").GetString(), Is.EqualTo("RESOURCE_CONFLICT"));
            Assert.That(
                refusal.RootElement.GetProperty("reason").GetString(),
                Is.EqualTo(FailureReasons.RevisionConflict.Code)
            );
            // A status that no service refused has a code and no reason.
            Assert.That(bare.RootElement.GetProperty("code").GetString(), Is.EqualTo("HTTP_ERROR"));
            Assert.That(bare.RootElement.TryGetProperty("reason", out _), Is.False);
        });
    }

    private static HttpRequestMessage Command(HttpMethod method, string address, string token, string? body = null)
    {
        var request = new HttpRequestMessage(method, address);
        request.Headers.Authorization = new("Bearer", token);
        if (body is not null)
        {
            request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
            request.Content = new StringContent(body, Encoding.UTF8, Json);
        }

        return request;
    }

    private static async Task<Guid> Session(ChatFactory factory, HttpClient client)
    {
        using var request = Command(
            HttpMethod.Post,
            Sessions,
            factory.Token(),
            $"{{\"schoolId\":\"{factory.World.School}\"}}"
        );
        using var response = await client.SendAsync(request);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        using var session = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return session.RootElement.GetProperty("sessionId").GetGuid();
    }

    [Test]
    public async Task An_accepted_command_is_answered_with_json_and_the_place_of_what_it_created()
    {
        await using var factory = new ChatFactory(Database);
        using var client = factory.Client();
        using var request = new HttpRequestMessage(HttpMethod.Post, Sessions);
        request.Headers.Authorization = new("Bearer", factory.Token());
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        request.Content = new StringContent($"{{\"schoolId\":\"{factory.World.School}\"}}", Encoding.UTF8, Json);

        using var response = await client.SendAsync(request);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        Assert.That(response.Content.Headers.ContentType?.ToString(), Is.EqualTo("application/json; charset=utf-8"));
        using var session = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(
            session.RootElement.EnumerateObject().Select(property => property.Name),
            Is.EqualTo(new[] { "sessionId", "schoolId", "status", "revision", "createdAt", "executionProfile" })
        );
        Assert.That(
            response.Headers.Location?.OriginalString,
            Is.EqualTo(
                $"{Sessions}/{session.RootElement.GetProperty("sessionId").GetGuid()}?schoolId={factory.World.School}"
            )
        );
    }

    /// <summary>Checks the problem format and returns the title.</summary>
    private static async Task<string?> AssertProblem(HttpResponseMessage response, int status, string code)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.That(
            (int)response.StatusCode == status,
            Is.True,
            $"Expected {status}, got {(int)response.StatusCode}: {text}"
        );
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        using var problem = JsonDocument.Parse(text);
        Assert.That(problem.RootElement.GetProperty("status").GetInt32(), Is.EqualTo(status));
        Assert.That(problem.RootElement.GetProperty("code").GetString(), Is.EqualTo(code));
        Assert.That(string.IsNullOrWhiteSpace(problem.RootElement.GetProperty("correlationId").GetString()), Is.False);
        Assert.That(response.Headers.Contains("X-Correlation-ID"), Is.True);
        return problem.RootElement.GetProperty("title").GetString();
    }
}

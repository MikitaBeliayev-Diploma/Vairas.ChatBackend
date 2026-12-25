using System.Net;
using System.Text;
using System.Text.Json;
using Xunit;

namespace Vairas.ChatBackend.Tests;

/// <summary>
/// What a caller gets when the request never reaches a service: the status, the problem format and the code. These
/// answers are produced by the HTTP layer itself, so they are pinned separately from the business rules.
/// </summary>
[Trait("Category", "Http")]
public sealed class HttpBoundaryTests
{
    private const string Json = "application/json";
    private const string Sessions = "/api/v1/chat/sessions";

    [Theory]
    [InlineData("missing-idempotency-key", 400, "VALIDATION_FAILED")]
    [InlineData("malformed-idempotency-key", 400, "VALIDATION_FAILED")]
    [InlineData("malformed-json", 400, "VALIDATION_FAILED")]
    [InlineData("empty-body", 400, "VALIDATION_FAILED")]
    [InlineData("json-null", 400, "VALIDATION_FAILED")]
    [InlineData("plain-text-body", 415, "HTTP_ERROR")]
    public async Task A_command_that_cannot_be_read_is_answered_with_a_problem_before_any_service_runs(
        string variant,
        int status,
        string code
    )
    {
        await using var factory = new ChatFactory();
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
        Assert.Empty(factory.World.Database.Rows<Conversation>());
    }

    [Theory]
    [InlineData("/api/v1/chat/sessions", 400, "VALIDATION_FAILED")]
    [InlineData("/api/v1/chat/sessions?schoolId=not-a-guid", 400, "VALIDATION_FAILED")]
    [InlineData("/api/v1/chat/sessions?schoolId={school}&limit=many", 400, "VALIDATION_FAILED")]
    [InlineData("/api/v1/chat/sessions?schoolId={school}&before=yesterday", 400, "VALIDATION_FAILED")]
    [InlineData("/api/v1/chat/sessions/not-a-guid?schoolId={school}", 404, "HTTP_ERROR")]
    [InlineData("/api/v1/chat/unknown", 404, "HTTP_ERROR")]
    public async Task A_read_with_an_unreadable_address_is_answered_with_a_problem(string path, int status, string code)
    {
        await using var factory = new ChatFactory();
        using var client = factory.Client();
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            path.Replace("{school}", factory.World.School.ToString())
        );
        request.Headers.Authorization = new("Bearer", factory.Token());

        using var response = await client.SendAsync(request);

        await AssertProblem(response, status, code);
    }

    [Fact]
    public async Task A_request_without_a_token_is_answered_with_a_problem()
    {
        await using var factory = new ChatFactory();
        using var client = factory.Client();

        using var response = await client.GetAsync($"{Sessions}?schoolId={factory.World.School}");

        await AssertProblem(response, 401, "AUTHENTICATION_REQUIRED");
    }

    [Theory]
    [InlineData("foreign-conversation", 404, "NOT_FOUND")]
    [InlineData("stale-revision", 409, "RESOURCE_CONFLICT")]
    [InlineData("empty-message", 400, "VALIDATION_FAILED")]
    [InlineData("model-switched-off", 503, "DEPENDENCY_UNAVAILABLE")]
    public async Task A_refusal_of_a_service_is_answered_with_the_code_of_its_kind_and_the_reason_as_the_title(
        string variant,
        int status,
        string code
    )
    {
        await using var factory = new ChatFactory();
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
        Assert.Equal(reason.Message, title);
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
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var session = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return session.RootElement.GetProperty("sessionId").GetGuid();
    }

    [Fact]
    public async Task An_accepted_command_is_answered_with_json_and_the_place_of_what_it_created()
    {
        await using var factory = new ChatFactory();
        using var client = factory.Client();
        using var request = new HttpRequestMessage(HttpMethod.Post, Sessions);
        request.Headers.Authorization = new("Bearer", factory.Token());
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        request.Content = new StringContent($"{{\"schoolId\":\"{factory.World.School}\"}}", Encoding.UTF8, Json);

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("application/json; charset=utf-8", response.Content.Headers.ContentType?.ToString());
        using var session = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(
            new[] { "sessionId", "schoolId", "status", "revision", "createdAt", "executionProfile" },
            session.RootElement.EnumerateObject().Select(property => property.Name)
        );
        Assert.Equal(
            $"{Sessions}/{session.RootElement.GetProperty("sessionId").GetGuid()}?schoolId={factory.World.School}",
            response.Headers.Location?.OriginalString
        );
    }

    /// <summary>Checks the problem format and returns the title.</summary>
    private static async Task<string?> AssertProblem(HttpResponseMessage response, int status, string code)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True((int)response.StatusCode == status, $"Expected {status}, got {(int)response.StatusCode}: {text}");
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var problem = JsonDocument.Parse(text);
        Assert.Equal(status, problem.RootElement.GetProperty("status").GetInt32());
        Assert.Equal(code, problem.RootElement.GetProperty("code").GetString());
        Assert.False(string.IsNullOrWhiteSpace(problem.RootElement.GetProperty("correlationId").GetString()));
        Assert.True(response.Headers.Contains("X-Correlation-ID"));
        return problem.RootElement.GetProperty("title").GetString();
    }
}

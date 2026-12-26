namespace Vairas.ChatBackend.Configuration;

/// <summary>
/// Completes the generated OpenAPI document with what the code does not say: the description of the service, how
/// a caller authenticates, the refusals every operation may answer with and the order of tags and paths.
/// </summary>
public sealed class ApiDocumentTransformer(IConfiguration configuration) : IOpenApiDocumentTransformer
{
    /// <summary>Summaries of operations that have no XML documentation comment.</summary>
    private static readonly Dictionary<string, string> Summaries = new(StringComparer.Ordinal)
    {
        ["createChatSession"] = "Start a private conversation with the assistant in the selected school.",
        ["listChatSessions"] = "List the caller's own conversations in the selected school.",
        ["getChatSession"] = "Read one of the caller's conversations.",
        ["getChatHistory"] = "Read the messages of one of the caller's conversations in order.",
        ["sendChatMessage"] =
            "Send a message; the assistant answers from fresh owner facts and may prepare one change preview.",
        ["getAssistantRun"] = "Read the state of one assistant run.",
        ["archiveChatSession"] = "Archive a conversation; no further message is accepted.",
        ["getChatActionPreview"] = "Read a prepared change exactly as the caller is asked to confirm it.",
        ["recordExactChatApproval"] =
            "Record the caller's explicit approval of exactly one preview; nothing is executed.",
        ["executeConfirmedChatLessonAction"] =
            "Approve and execute exactly one prepared lesson change through the owning service.",
        ["getChatLessonExecution"] = "Read the outcome of an executed lesson change.",
        ["authorizeExactChatLessonAction"] =
            "Tell the owning service whether one exact lesson action was confirmed by its user.",
        ["getAssistantAudit"] =
            "List who requested and confirmed assistant-prepared changes in the school, with outcomes.",
        ["queryRecordedChatConfirmation"] = "Tell a workload whether one exact preview was confirmed by one identity.",
    };

    private const string DefaultAuthBaseUrl = "https://localhost:7100/";
    private const string UserSecurityScheme = "bearerAuth";
    private const string WorkloadSecurityScheme = "workloadOAuth";

    /// <summary>The order of the tags in the document; the internal checks come after what a person uses.</summary>
    private static readonly string[] TagOrder =
    [
        ApiConstants.ChatTag,
        ApiConstants.ServiceTag,
        ApiConstants.InternalTag,
    ];

    /// <summary>
    /// The order of the paths in the document: a conversation from its start to an executed change, then the audit
    /// of the school and the checks other services make. A path that is not listed here comes after them.
    /// </summary>
    private static readonly string[] PathOrder =
    [
        "/api/v1/chat/sessions",
        "/api/v1/chat/sessions/{sessionId}",
        "/api/v1/chat/sessions/{sessionId}/messages",
        "/api/v1/chat/sessions/{sessionId}/runs/{runId}",
        "/api/v1/chat/sessions/{sessionId}/archive",
        "/api/v1/chat/action-previews/{previewId}",
        "/api/v1/chat/action-previews/{previewId}/confirmations",
        "/api/v1/chat/action-previews/{previewId}/executions",
        "/api/v1/chat/action-previews/{previewId}/execution",
        "/internal/v1/chat/lesson-authorizations/validate",
        "/api/v1/schools/{schoolId}/assistant-audit",
        "/internal/v1/chat/confirmations/validate",
    ];

    public Task TransformAsync(
        OpenApiDocument document,
        OpenApiDocumentTransformerContext context,
        CancellationToken ct
    )
    {
        DescribeService(document);
        AddSecuritySchemes(document);
        foreach (var (path, item) in document.Paths)
        {
            foreach (var (_, operation) in item.Operations ?? [])
            {
                RequireToken(document, path, operation);
                AddRefusals(operation);
                AddOriginHeader(path, operation);
                AddSummary(operation);
            }
        }

        Order(document);
        return Task.CompletedTask;
    }

    private static void DescribeService(OpenApiDocument document)
    {
        document.Info.Title = "Vairas Chat Backend API";
        document.Info.Version = "1.0.0";
        document.Info.Description =
            "Private school-scoped conversations. PreviewOnlyV1 records consent only. Explicitly enabled ConfirmedLessonActionsV1 executes exact Administrator-approved practical booking and rescheduling with owner receipts and uncertainty recovery. Recorded-evidence queries always report executionAllowed=false; separate Scheduling-only authorization binds one command.";
    }

    private void AddSecuritySchemes(OpenApiDocument document)
    {
        document.Components ??= new();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        document.Components.SecuritySchemes[UserSecurityScheme] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
        };
        document.Components.SecuritySchemes[WorkloadSecurityScheme] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.OAuth2,
            Flows = new OpenApiOAuthFlows
            {
                ClientCredentials = new OpenApiOAuthFlow
                {
                    TokenUrl = new Uri(
                        new Uri(configuration[ConfigurationConstants.AuthBaseUrlKey] ?? DefaultAuthBaseUrl),
                        IntegrationConstants.TokenPath
                    ),
                    Scopes = new Dictionary<string, string>
                    {
                        [SecurityConstants.ConfirmationValidateScope] =
                            "Query recorded intent; no dispatch authorization",
                        [LessonActions.AuthorizationScope] =
                            "Scheduling-only validation of an exact persisted execution or recovery intent",
                    },
                },
            },
        };
    }

    /// <summary>A person calls with a user token; another service calls an internal route with the scope of that route.</summary>
    private static void RequireToken(OpenApiDocument document, string path, OpenApiOperation operation)
    {
        var internalRoute = path.StartsWith("/internal/", StringComparison.Ordinal);
        operation.Security =
        [
            new()
            {
                [
                    new OpenApiSecuritySchemeReference(
                        internalRoute ? WorkloadSecurityScheme : UserSecurityScheme,
                        document
                    )
                ] = internalRoute
                    ?
                    [
                        path.Contains("lesson-authorizations", StringComparison.Ordinal)
                            ? LessonActions.AuthorizationScope
                            : SecurityConstants.ConfirmationValidateScope,
                    ]
                    : [],
            },
        ];
    }

    /// <summary>Every operation may be refused in the same ways; the document says so once for each of them.</summary>
    private static void AddRefusals(OpenApiOperation operation)
    {
        operation.Responses ??= new();
        foreach (var status in new[] { "400", "401", "403", "404", "409", "422", "429", "503" })
        {
            operation.Responses.TryAdd(
                status,
                new OpenApiResponse
                {
                    Description = status switch
                    {
                        "400" => "Invalid input",
                        "401" => "Authentication required",
                        "403" => "Permission denied",
                        "404" => "Missing or concealed resource",
                        "409" => "Revision, scope or idempotency conflict",
                        "422" => "Owner rejected input",
                        "429" => "Rate limit exceeded",
                        _ => "Dependency or model unavailable",
                    },
                    Content = new Dictionary<string, OpenApiMediaType>
                    {
                        [ApiConstants.ProblemContentType] = new()
                        {
                            Schema = new OpenApiSchema { Type = JsonSchemaType.Object },
                        },
                    },
                }
            );
        }
    }

    /// <summary>The header ConfirmationOriginMiddleware requires is not a parameter of any action, so it is added here.</summary>
    private static void AddOriginHeader(string path, OpenApiOperation operation)
    {
        if (
            !path.EndsWith("/confirmations", StringComparison.Ordinal)
            && !path.EndsWith("/executions", StringComparison.Ordinal)
        )
        {
            return;
        }

        operation.Parameters ??= [];
        operation.Parameters.Add(
            new OpenApiParameter
            {
                Name = "Origin",
                In = ParameterLocation.Header,
                Required = true,
                Schema = new OpenApiSchema { Type = JsonSchemaType.String },
                Description = "Exact configured first-party HTTPS origin.",
            }
        );
    }

    private static void AddSummary(OpenApiOperation operation)
    {
        if (
            string.IsNullOrWhiteSpace(operation.Summary)
            && operation.OperationId is { } known
            && Summaries.TryGetValue(known, out var summary)
        )
        {
            operation.Summary = summary;
        }
    }

    /// <summary>
    /// Without this the tags and the paths follow the order in which the controllers were found, which says nothing
    /// to a reader and changes when a controller is renamed.
    /// </summary>
    private static void Order(OpenApiDocument document)
    {
        if (document.Tags is not null)
        {
            document.Tags = new SortedSet<OpenApiTag>(
                document.Tags,
                Comparer<OpenApiTag>.Create(
                    (left, right) =>
                        (Position(TagOrder, left.Name), left.Name).CompareTo(
                            (Position(TagOrder, right.Name), right.Name)
                        )
                )
            );
        }

        var paths = document.Paths.OrderBy(path => Position(PathOrder, path.Key)).ToList();
        document.Paths.Clear();
        foreach (var (route, item) in paths)
        {
            document.Paths.Add(route, item);
        }
    }

    private static int Position(string[] order, string? name)
    {
        var index = Array.IndexOf(order, name);
        return index < 0 ? order.Length : index;
    }
}

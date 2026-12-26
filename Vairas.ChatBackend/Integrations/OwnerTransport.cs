namespace Vairas.ChatBackend.Integrations;

/// <summary>
/// Sends one JSON request to a service that owns data and returns its JSON reply. What the owner wrote in a refusal
/// is never passed on: the refusal becomes the exception of its kind with a reason of this service. A reply that
/// is too large, nested too deep or repeats a property name is treated as no reply.
/// </summary>
public sealed class OwnerTransport(HttpClient http, IWorkloadTokens workload, IHttpContextAccessor context)
{
    private const int ReadBufferBytes = 8192;

    /// <param name="userBearer">The token of the user the call is made for; without it the service calls as itself.</param>
    /// <param name="concealForbidden">
    /// Answer a call the owner forbids as if the resource did not exist, so that its existence is not revealed.
    /// </param>
    public async Task<JsonElement> SendAsync(
        string origin,
        string path,
        HttpMethod method,
        object? body,
        string? userBearer,
        CancellationToken ct,
        bool concealForbidden = true
    )
    {
        try
        {
            using var request = new HttpRequestMessage(method, new Uri(new Uri(origin), path));
            request.Headers.Authorization = new AuthenticationHeaderValue(
                SecurityConstants.BearerScheme,
                userBearer ?? await workload.GetAsync(ct)
            );
            request.Headers.Add(
                ApiConstants.CorrelationIdHeader,
                CorrelationMiddleware.GetOutgoingId(context.HttpContext)
            );
            if (body is not null)
            {
                request.Content = JsonContent.Create(body, options: Wire.Json);
            }

            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode)
            {
                throw ToRefusal((int)response.StatusCode, concealForbidden);
            }

            var bytes = await ReadLimitedAsync(response, ct);
            using var document = JsonDocument.Parse(
                bytes,
                new JsonDocumentOptions { MaxDepth = IntegrationConstants.MaxJsonDepth }
            );
            RequireUniqueNames(document.RootElement);
            return document.RootElement.Clone();
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new ServiceUnavailableException(FailureReasons.OwnerTimeout);
        }
        catch (HttpRequestException)
        {
            throw new ServiceUnavailableException(FailureReasons.OwnerUnavailable);
        }
        catch (JsonException)
        {
            throw new ServiceUnavailableException(FailureReasons.OwnerResponseInvalid);
        }
    }

    private static VairasBaseException ToRefusal(int status, bool concealForbidden)
    {
        return status switch
        {
            StatusCodes.Status401Unauthorized => new UnauthorizedException(FailureReasons.SessionInvalid),
            StatusCodes.Status403Forbidden when !concealForbidden => new ForbiddenException(
                FailureReasons.ProfileInactive
            ),
            StatusCodes.Status403Forbidden or StatusCodes.Status404NotFound => new NotFoundException(
                FailureReasons.ResourceNotAvailable
            ),
            StatusCodes.Status409Conflict => new ConflictException(FailureReasons.OwnerConflict),
            StatusCodes.Status400BadRequest or StatusCodes.Status422UnprocessableEntity =>
                new UnprocessableEntityException(FailureReasons.OwnerInputRejected),
            _ => new ServiceUnavailableException(FailureReasons.DependencyUnavailable),
        };
    }

    /// <summary>Reads the reply, but no more of it than the service is ready to keep in memory.</summary>
    private static async Task<byte[]> ReadLimitedAsync(HttpResponseMessage response, CancellationToken ct)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var bytes = new MemoryStream();
        var buffer = new byte[ReadBufferBytes];
        for (var length = await stream.ReadAsync(buffer, ct); length != 0; length = await stream.ReadAsync(buffer, ct))
        {
            if (bytes.Length + length > IntegrationConstants.MaxResponseBytes)
            {
                throw new ServiceUnavailableException(FailureReasons.OwnerResponseTooLarge);
            }

            await bytes.WriteAsync(buffer.AsMemory(0, length), ct);
        }

        return bytes.ToArray();
    }

    /// <summary>
    /// A JSON object that names a property twice can be read differently by two readers. Such a reply is refused
    /// at every level of nesting.
    /// </summary>
    private static void RequireUniqueNames(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var properties = element.EnumerateObject().ToArray();
            if (properties.Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != properties.Length)
            {
                throw new ServiceUnavailableException(FailureReasons.OwnerResponseInvalid);
            }

            foreach (var property in properties)
            {
                RequireUniqueNames(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                RequireUniqueNames(item);
            }
        }
    }
}

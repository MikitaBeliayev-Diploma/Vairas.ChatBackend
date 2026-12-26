namespace Vairas.ChatBackend.Integrations;

/// <summary>
/// Asks Authentication for the tokens the tool server accepts. Such a token is issued for one purpose: its scope
/// names the tool, and a token exchanged for a user also names the school. The caller checks the reply, because
/// what has to be in it depends on the purpose.
/// </summary>
public sealed class DelegationClient(HttpClient http, DependencyOptions dependencies)
{
    public const string AccessTokenType = "urn:ietf:params:oauth:token-type:access_token";

    private const string TokenExchangeGrant = "urn:ietf:params:oauth:grant-type:token-exchange";
    private const string ClientCredentialsGrant = "client_credentials";

    /// <summary>Exchanges the token of a user for one that lets this service call the tool server for that user.</summary>
    /// <param name="resource">The address of the tool server; the token is valid nowhere else.</param>
    /// <param name="lessonAction">
    /// The exact lesson action the token is bound to, as JSON; null for a tool that reads or prepares a preview.
    /// </param>
    public Task<HttpResponseMessage> ExchangeAsync(
        string userBearer,
        string resource,
        string scope,
        Guid schoolId,
        string? lessonAction,
        CancellationToken ct
    )
    {
        var fields = Credentials(TokenExchangeGrant);
        fields["subject_token"] = userBearer;
        fields["subject_token_type"] = AccessTokenType;
        fields["resource"] = resource;
        fields["scope"] = scope;
        fields["school_id"] = schoolId.ToString("D");
        if (lessonAction is not null)
        {
            fields["lesson_action"] = lessonAction;
        }

        return PostAsync(fields, ct);
    }

    /// <summary>Asks for a token of the service itself, for a call in which no user takes part.</summary>
    public Task<HttpResponseMessage> RequestOwnAsync(string scope, CancellationToken ct)
    {
        var fields = Credentials(ClientCredentialsGrant);
        fields["scope"] = scope;
        return PostAsync(fields, ct);
    }

    private Dictionary<string, string> Credentials(string grantType)
    {
        return new()
        {
            ["grant_type"] = grantType,
            ["client_id"] = dependencies.ClientId,
            ["client_secret"] = dependencies.ClientSecret,
        };
    }

    private Task<HttpResponseMessage> PostAsync(Dictionary<string, string> fields, CancellationToken ct)
    {
        return http.PostAsync(
            new Uri(new Uri(dependencies.AuthBaseUrl), IntegrationConstants.TokenPath),
            new FormUrlEncodedContent(fields),
            ct
        );
    }
}

using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace HttpApiConventions;

public static class OpenApiDocumentConventions
{
    private const string ProblemJsonMediaType = "application/problem+json";

    public static void DescribeDocument(OpenApiDocument document, string title, string description)
    {
        document.Info = new OpenApiInfo
        {
            Title = title,
            Description = description,
            Version = OpenApiConventionsServiceCollectionExtensions.DocumentName,
            License = new OpenApiLicense { Name = "Proprietary", Identifier = "LicenseRef-Proprietary" },
            Contact = new OpenApiContact { Name = "Pricing platform team" },
        };
    }

    public static void DeclareOAuthSecurityScheme(OpenApiDocument document, ApiSecurityOptions securityOptions, IReadOnlyList<ApiScope> scopes)
    {
        var authority = securityOptions.Authority.TrimEnd('/');
        var scopeDescriptions = scopes.ToDictionary(scope => scope.Name, scope => scope.Description);
        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        document.Components.SecuritySchemes[OpenApiConventionsServiceCollectionExtensions.OAuthSecuritySchemeName] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.OAuth2,
            Description = "OAuth 2.0 issued by the platform identity provider.",
            Flows = new OpenApiOAuthFlows
            {
                AuthorizationCode = new OpenApiOAuthFlow
                {
                    AuthorizationUrl = new Uri($"{authority}/protocol/openid-connect/auth", UriKind.RelativeOrAbsolute),
                    TokenUrl = new Uri($"{authority}/protocol/openid-connect/token", UriKind.RelativeOrAbsolute),
                    Scopes = scopeDescriptions,
                },
                ClientCredentials = new OpenApiOAuthFlow
                {
                    TokenUrl = new Uri($"{authority}/protocol/openid-connect/token", UriKind.RelativeOrAbsolute),
                    Scopes = scopeDescriptions,
                },
            },
        };
    }

    public static void DescribeSecurityOfOperation(OpenApiOperation operation, OpenApiOperationTransformerContext context)
    {
        var endpointMetadata = context.Description.ActionDescriptor.EndpointMetadata;
        if (endpointMetadata.OfType<IAllowAnonymous>().Any())
        {
            return;
        }

        var requiredScopes = endpointMetadata.OfType<RequiredScopeMetadata>().Select(metadata => metadata.Scope.Name).ToList();
        operation.Security ??= [];
        operation.Security.Add(new OpenApiSecurityRequirement
        {
            [new OpenApiSecuritySchemeReference(OpenApiConventionsServiceCollectionExtensions.OAuthSecuritySchemeName, context.Document)] = requiredScopes,
        });

        operation.Responses ??= [];
        AddProblemResponseWhenMissing(operation, StatusCodes.Status401Unauthorized, "The caller is not authenticated.");
        AddProblemResponseWhenMissing(operation, StatusCodes.Status403Forbidden, "The caller lacks the required scope.");
        AddProblemResponseWhenMissing(operation, StatusCodes.Status429TooManyRequests, "The caller exceeded its rate limit.");
    }

    public static void DescribeUnreadableRequestsOfOperation(OpenApiOperation operation, OpenApiOperationTransformerContext context)
    {
        operation.Responses ??= [];
        var parameters = context.Description.ParameterDescriptions;
        if (operation.RequestBody is not null || parameters.Any(parameter => parameter.Type != typeof(string)))
        {
            AddProblemResponseWhenMissing(operation, StatusCodes.Status400BadRequest, "A value of the request cannot be read.");
        }

        if (operation.RequestBody is not null)
        {
            AddProblemResponseWhenMissing(operation, StatusCodes.Status415UnsupportedMediaType, "The body is not in a documented media type.");
        }

        if (parameters.Any(parameter => parameter.RouteInfo?.Constraints?.Any() == true))
        {
            AddProblemResponseWhenMissing(operation, StatusCodes.Status404NotFound, "The address names nothing: one of its parts does not have the expected form.");
        }
    }

    private static void AddProblemResponseWhenMissing(OpenApiOperation operation, int statusCode, string description)
    {
        var key = statusCode.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (operation.Responses!.ContainsKey(key))
        {
            return;
        }

        operation.Responses[key] = new OpenApiResponse
        {
            Description = description,
            Content = new Dictionary<string, IOpenApiMediaType> { [ProblemJsonMediaType] = new OpenApiMediaType() },
        };
    }

    public static void DescribeWords(OpenApiSchema schema, OpenApiSchemaTransformerContext context)
    {
        if (context.JsonPropertyInfo?.AttributeProvider?.GetCustomAttributes(typeof(DocumentedWordsAttribute), false) is not [DocumentedWordsAttribute documented])
        {
            return;
        }

        var described = schema.Items as OpenApiSchema ?? schema;
        described.Enum = [.. documented.Words.Select(word => JsonValue.Create(word))];
    }
}

using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;

namespace HttpApiConventions;

public static class OpenApiConventionsServiceCollectionExtensions
{
    public const string OAuthSecuritySchemeName = "oauth2";
    public const string DocumentName = "v1";

    public static IServiceCollection AddConventionalOpenApi(
        this IServiceCollection services,
        string title,
        string description,
        IReadOnlyList<ApiScope> scopes)
    {
        services.AddOpenApi(DocumentName, options =>
        {
            options.OpenApiVersion = OpenApiSpecVersion.OpenApi3_1;
            options.AddDocumentTransformer((document, context, _) =>
            {
                var securityOptions = context.ApplicationServices.GetService<ApiSecurityOptions>() ?? new ApiSecurityOptions();
                OpenApiDocumentConventions.DescribeDocument(document, title, description);
                OpenApiDocumentConventions.DeclareOAuthSecurityScheme(document, securityOptions, scopes);
                return Task.CompletedTask;
            });
            options.AddOperationTransformer((operation, context, _) =>
            {
                OpenApiDocumentConventions.DescribeSecurityOfOperation(operation, context);
                OpenApiDocumentConventions.DescribeUnreadableRequestsOfOperation(operation, context);
                return Task.CompletedTask;
            });
            options.AddSchemaTransformer((schema, context, _) =>
            {
                OpenApiDocumentConventions.DescribeWords(schema, context);
                return Task.CompletedTask;
            });
        });
        return services;
    }
}

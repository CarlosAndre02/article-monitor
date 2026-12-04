using ArticleMonitor.Api.Security;
using Microsoft.OpenApi;
using Scalar.AspNetCore;

namespace ArticleMonitor.Api.Documentation;

/// <summary>
/// The OpenAPI specification, generated from the endpoints, at <c>/openapi/v1.json</c>, and a page that reads it
/// and calls the API, at <c>/scalar</c>. Only in Development: elsewhere they would be a map of the API open to
/// anyone who reaches it.
/// </summary>
internal static class OpenApiDocumentation
{
    public static IServiceCollection AddApiDocumentation(this IServiceCollection services) =>
        services.AddOpenApi(options => options.AddDocumentTransformer((document, _, _) =>
        {
            DeclareApiKey(document);
            return Task.CompletedTask;
        }));

    public static WebApplication MapApiDocumentation(this WebApplication app)
    {
        if (!app.Environment.IsDevelopment()) return app;

        // Anonymous so they open without the key; the fallback policy would otherwise ask for it. The calls made
        // from the page still need it: it is typed there, never written into the page.
        app.MapOpenApi().AllowAnonymous();
        app.MapScalarApiReference(page => page
                .WithTitle("Article Monitor API")
                .AddPreferredSecuritySchemes([ApiKeyAuthentication.SchemeName]))
            .AllowAnonymous();

        return app;
    }

    // Without it, the specification would not say that every operation needs the key header.
    private static void DeclareApiKey(OpenApiDocument document)
    {
        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        document.Components.SecuritySchemes[ApiKeyAuthentication.SchemeName] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.ApiKey,
            In = ParameterLocation.Header,
            Name = ApiKeyAuthentication.HeaderName,
            Description = "Key shared between the API and its clients.",
        };

        document.Security =
        [
            new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference(ApiKeyAuthentication.SchemeName, document)] = [],
            },
        ];
    }
}

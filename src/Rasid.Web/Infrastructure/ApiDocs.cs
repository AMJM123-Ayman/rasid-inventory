using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using Scalar.AspNetCore;

namespace Rasid.Web.Infrastructure;

/// <summary>
/// The OpenAPI description of /api/v1 and a page to read and try it. On in Development; the demo turns it on with
/// ApiDocs:Enabled so reviewers can call the API with a token from /api/v1/auth/token.
/// </summary>
public static class ApiDocs
{
    public const string Enabled = "ApiDocs:Enabled";
    public const string ViewerPath = "/api-docs";
    public const string DocumentPath = "/openapi/v1.json";

    public static IServiceCollection AddRasidApiDocs(this IServiceCollection services) =>
        services.AddOpenApi(options =>
        {
            // Only the API: the screens are MVC actions too, but they are pages, not endpoints to call.
            options.ShouldInclude = description => description.RelativePath?.StartsWith("api/", StringComparison.Ordinal) == true;
            options.AddDocumentTransformer((document, _, _) =>
            {
                document.Info = new OpenApiInfo
                {
                    Title = "Rasid API",
                    Version = "v1",
                    Description = "Stock and VAT invoicing for several companies. Get a token from POST /api/v1/auth/token, then send it as a Bearer token. Every call works inside the company in the token.",
                };
                document.Components ??= new OpenApiComponents();
                document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
                document.Components.SecuritySchemes["Bearer"] = new OpenApiSecurityScheme
                {
                    Type = SecuritySchemeType.Http,
                    Scheme = "bearer",
                    BearerFormat = "JWT",
                };
                document.Security = [new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference("Bearer", document)] = [] }];
                return Task.CompletedTask;
            });
        });

    public static void MapRasidApiDocs(this WebApplication app)
    {
        app.MapOpenApi(DocumentPath).AllowAnonymous();
        // Only the reference itself: the viewer's telemetry, AI chat, MCP link and hosting toolbar would send
        // visitors' activity to a third party and read as an advert on a portfolio demo.
        app.MapScalarApiReference(ViewerPath, options => options
                .WithTitle("Rasid API")
                .WithOpenApiRoutePattern(DocumentPath)
                .DisableTelemetry()
                .DisableAgent()
                .DisableMcp()
                .HideDeveloperTools()
                .HideOpenInAiLinks()
                .HideModels())
            .AllowAnonymous();
    }
}

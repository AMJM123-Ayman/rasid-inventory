namespace Rasid.Web.Infrastructure;

/// <summary>
/// Browser-side protections on every response. The CSP allows only this site's own scripts, styles and fonts;
/// inline style attributes stay allowed because the charts size their bars with them. The API docs page is left
/// without a CSP: its viewer is a third-party bundle with its own inline script.
/// </summary>
public static class SecurityHeaders
{
    public const string ContentSecurityPolicy =
        "default-src 'self'; script-src 'self'; style-src 'self'; style-src-attr 'unsafe-inline'; img-src 'self' data:; " +
        "font-src 'self'; connect-src 'self'; frame-ancestors 'self'; base-uri 'self'; form-action 'self'; object-src 'none'";

    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            var headers = context.Response.Headers;
            headers.XContentTypeOptions = "nosniff";
            // Same origin only, so the app can still frame its own pages but no other site can (clickjacking).
            headers.XFrameOptions = "SAMEORIGIN";
            // A page can tighten this (the invitation page sends no referrer at all).
            headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
            if (!context.Request.Path.StartsWithSegments(ApiDocs.ViewerPath))
            {
                headers.ContentSecurityPolicy = ContentSecurityPolicy;
            }

            await next();
        });
}

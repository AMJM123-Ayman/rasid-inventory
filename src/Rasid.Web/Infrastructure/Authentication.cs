using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Rasid.Infrastructure.Identity;

namespace Rasid.Web.Infrastructure;

public static class Authentication
{
    /// <summary>Picks JWT for <c>/api</c> and the cookie for everything else.</summary>
    public const string Scheme = "Rasid";

    public static IServiceCollection AddRasidAuthentication(this IServiceCollection services)
    {
        services.AddAuthentication(Scheme)
            // The API never reads the cookie, so a page on another site cannot call it with the user's session.
            .AddPolicyScheme(Scheme, Scheme, options => options.ForwardDefaultSelector = context =>
                context.Request.Path.StartsWithSegments("/api")
                    ? JwtBearerDefaults.AuthenticationScheme
                    : CookieAuthenticationDefaults.AuthenticationScheme)
            .AddJwtBearer()
            .AddCookie(options =>
            {
                options.Cookie.Name = "rasid.auth";
                options.Cookie.HttpOnly = true;
                // Secure whenever the request is https. Local Docker runs plain http; a public deploy must be https only (known issues).
                options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
                options.Cookie.SameSite = SameSiteMode.Lax;
                options.ExpireTimeSpan = TimeSpan.FromHours(8);
                options.SlidingExpiration = true;
                options.Events.OnRedirectToLogin = context => RedirectInLanguage(context, "sign-in");
                options.Events.OnRedirectToAccessDenied = context => RedirectInLanguage(context, "access-denied");
                options.Events.OnValidatePrincipal = SessionCheck.ValidateCookieAsync;
            });

        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtOptions>>((bearer, jwtOptions) =>
            {
                var jwt = jwtOptions.Value;
                // Keep claim names as issued ("sub", "tid", "role") instead of the long WS-Federation URIs.
                bearer.MapInboundClaims = false;
                bearer.Events = new JwtBearerEvents { OnTokenValidated = SessionCheck.ValidateTokenAsync };
                bearer.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = jwt.Issuer,
                    ValidAudience = jwt.Audience,
                    IssuerSigningKey = TokenService.SigningKey(jwt),
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    NameClaimType = "sub",
                    RoleClaimType = "role",
                    ClockSkew = TimeSpan.FromSeconds(30),
                };
            });

        // Deny by default: an endpoint someone forgot to protect is closed, not open.
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

        return services;
    }

    private static Task RedirectInLanguage(RedirectContext<CookieAuthenticationOptions> context, string page)
    {
        var culture = Localization.CultureOf(context.Request.Path);
        var target = $"/{culture}/{page}";
        if (page == "sign-in")
        {
            target += QueryString.Create("ReturnUrl", context.Request.PathBase + context.Request.Path + context.Request.QueryString);
        }

        context.Response.Redirect(target);
        return Task.CompletedTask;
    }
}

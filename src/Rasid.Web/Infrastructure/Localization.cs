using System.Globalization;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Localization.Routing;

namespace Rasid.Web.Infrastructure;

public static class Localization
{
    public const string Arabic = "ar";
    public const string English = "en";
    public const string RouteKey = "culture";

    public static readonly IReadOnlyList<string> Supported = [Arabic, English];

    public static string CultureOf(PathString path)
    {
        var first = path.Value?.Split('/', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        return first is not null && Supported.Contains(first) ? first : Arabic;
    }

    public static string Other(string culture) => culture == Arabic ? English : Arabic;

    /// <summary>The same page in the other language, so switching does not send the user back to the start.</summary>
    public static string SwitchUrl(HttpRequest request)
    {
        var path = request.Path.Value ?? "/";
        var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0 || !Supported.Contains(segments[0]))
        {
            return "/" + Other(CultureOf(path));
        }

        segments[0] = Other(segments[0]);
        return "/" + string.Join('/', segments) + request.QueryString;
    }

    /// <summary>
    /// Arabic with Western digits and separators and the Gregorian calendar, the same as the
    /// Arabic business products measured in the design notes and the PDF invoices.
    /// </summary>
    public static CultureInfo CreateArabic()
    {
        var culture = (CultureInfo)CultureInfo.GetCultureInfo(Arabic).Clone();
        var numbers = (NumberFormatInfo)CultureInfo.InvariantCulture.NumberFormat.Clone();
        numbers.CurrencySymbol = "";
        culture.NumberFormat = numbers;
        culture.DateTimeFormat.Calendar = new GregorianCalendar();
        return culture;
    }

    public static IServiceCollection AddRasidLocalization(this IServiceCollection services)
    {
        services.AddLocalization(options => options.ResourcesPath = "Resources");
        services.Configure<RequestLocalizationOptions>(options =>
        {
            CultureInfo[] cultures = [CreateArabic(), (CultureInfo)CultureInfo.GetCultureInfo(English).Clone()];
            options.DefaultRequestCulture = new RequestCulture(cultures[0]);
            options.SupportedCultures = cultures;
            options.SupportedUICultures = cultures;
            options.RequestCultureProviders =
            [
                new RouteDataRequestCultureProvider { RouteDataStringKey = RouteKey, UIRouteDataStringKey = RouteKey },
                new CookieRequestCultureProvider(),
            ];
        });
        services.Configure<RouteOptions>(options => options.ConstraintMap[RouteKey] = typeof(CultureRouteConstraint));
        return services;
    }

    /// <summary>Remembers the language of the last page so <c>/</c> opens in it.</summary>
    public static IApplicationBuilder UseLanguageCookie(this IApplicationBuilder app) => app.Use(async (context, next) =>
    {
        if (context.GetRouteValue(RouteKey) is string culture)
        {
            var value = CookieRequestCultureProvider.MakeCookieValue(new RequestCulture(culture));
            if (context.Request.Cookies[CookieRequestCultureProvider.DefaultCookieName] != value)
            {
                context.Response.Cookies.Append(CookieRequestCultureProvider.DefaultCookieName, value, new CookieOptions
                {
                    Expires = DateTimeOffset.UtcNow.AddYears(1),
                    HttpOnly = true,
                    Secure = context.Request.IsHttps,
                    SameSite = SameSiteMode.Lax,
                    IsEssential = true,
                });
            }
        }

        await next();
    });

    private sealed class CultureRouteConstraint : IRouteConstraint
    {
        public bool Match(HttpContext? httpContext, IRouter? route, string routeKey, RouteValueDictionary values, RouteDirection routeDirection) =>
            values.TryGetValue(routeKey, out var value) && value is string culture && Supported.Contains(culture);
    }
}

using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Localization;
using Rasid.Web.Screens;

namespace Rasid.Web.Infrastructure;

public static class DemoSettings
{
    /// <summary>Shows the demo button on the sign-in page. Off unless the host turns it on.</summary>
    public const string Enabled = "Demo:Enabled";
}

/// <summary>
/// Refuses team and company changes in the shared demo company: an invitation would create a real account with
/// someone's email, and a renamed company would greet every later visitor until the next reset.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class LockedInDemoAttribute : Attribute, IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (!context.HttpContext.User.IsDemo())
        {
            await next();
            return;
        }

        var text = context.HttpContext.RequestServices.GetRequiredService<IStringLocalizer<SharedResource>>();
        var controller = (Controller)context.Controller;
        controller.TempData["Locked"] = text["DemoLocked"].Value;
        var path = context.HttpContext.Request.Path.Value ?? "/";
        // Back to the page the form sits on: /ar/users/... -> /ar/users, /ar/settings -> /ar/settings.
        var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        context.Result = new LocalRedirectResult(segments.Length >= 2 ? $"/{segments[0]}/{segments[1]}" : "/");
    }
}

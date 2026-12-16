using System.Globalization;
using Microsoft.AspNetCore.Mvc;

namespace Rasid.Web.Screens;

/// <summary>Base for the browser screens: cookie sign-in, so every form post must carry the antiforgery token.</summary>
[AutoValidateAntiforgeryToken]
public abstract class ScreenController : Controller
{
    protected static string Culture => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
}

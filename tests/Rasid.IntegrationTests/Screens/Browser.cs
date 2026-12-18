using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;
using Rasid.IntegrationTests.Infrastructure;
using Xunit;

namespace Rasid.IntegrationTests.Screens;

/// <summary>A client that behaves like a browser: keeps cookies, does not follow redirects, posts forms with their antiforgery token.</summary>
internal static partial class Browser
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static HttpClient Open(WebApplicationFactory<Program> factory) =>
        // https, because the sign-in cookie is Secure and would not be sent back over http.
        factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    public static async Task<string> HtmlAsync(this HttpClient client, string url)
    {
        var response = await client.GetPathAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsStringAsync(Ct);
    }

    /// <summary>Opens the form page first, as a person would, and posts the fields with the token from it.</summary>
    public static async Task<HttpResponseMessage> SubmitAsync(this HttpClient client, string url, Dictionary<string, string> fields, string? postTo = null)
    {
        var html = await client.HtmlAsync(url);
        fields["__RequestVerificationToken"] = TokenPattern().Match(html).Groups[1].Value;
        return await client.PostRawAsync(postTo ?? url, fields);
    }

    public static Task<HttpResponseMessage> PostRawAsync(this HttpClient client, string url, Dictionary<string, string> fields) =>
        client.PostAsync(new Uri(url, UriKind.Relative), new FormUrlEncodedContent(fields), Ct);

    public static async Task<string> BodyAsync(this HttpResponseMessage response) =>
        await response.Content.ReadAsStringAsync(Ct);

    public static async Task<(HttpClient Client, string Email)> SignUpAsync(WebApplicationFactory<Program> factory, string culture = "ar")
    {
        var client = Open(factory);
        var email = Http.NewEmail();
        var response = await client.SubmitAsync($"/{culture}/sign-up", new()
        {
            ["CompanyName"] = "شركة النور للتجارة",
            ["Country"] = "Egypt",
            ["Email"] = email,
            ["Password"] = TestCompany.Password,
        });
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        return (client, email);
    }

    public static async Task<Guid> CreateWarehouseAsync(this HttpClient client, string code, string name)
    {
        var response = await client.SubmitAsync("/ar/warehouses/new", new() { ["Code"] = code, ["Name"] = name, ["IsActive"] = "true" });
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var list = await client.HtmlAsync("/ar/warehouses");
        // Codes are stored upper-case, whatever was typed.
        var row = list[list.IndexOf(code.Trim().ToUpperInvariant(), StringComparison.Ordinal)..];
        return Guid.Parse(EditLinkPattern().Match(row).Groups[1].Value);
    }

    public static string TokenIn(string html) => TokenPattern().Match(html).Groups[1].Value;

    public static string VersionIn(string html) => VersionPattern().Match(html).Groups[1].Value;

    [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"")]
    private static partial Regex TokenPattern();

    [GeneratedRegex("/warehouses/([0-9a-f-]{36})/edit")]
    private static partial Regex EditLinkPattern();

    [GeneratedRegex("name=\"Version\" value=\"([^\"]*)\"")]
    private static partial Regex VersionPattern();
}

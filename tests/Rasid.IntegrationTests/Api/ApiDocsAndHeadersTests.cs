using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Rasid.IntegrationTests.Infrastructure;
using Rasid.IntegrationTests.Screens;
using Xunit;

namespace Rasid.IntegrationTests.Api;

[Collection(ApiCollection.Name)]
public sealed class ApiDocsAndHeadersTests(RasidApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_api_description_lists_the_api_only_and_says_how_to_sign_in()
    {
        await using var site = factory.WithWebHostBuilder(b => b.UseSetting("ApiDocs:Enabled", "true"));
        var client = Browser.Open(site);

        var json = await client.GetPathAsync("/openapi/v1.json");
        var bare = await client.GetPathAsync("/api-docs");
        var viewer = await client.GetPathAsync("/api-docs/");
        var script = await client.GetPathAsync("/api-docs/scalar.js");

        Assert.Equal(HttpStatusCode.OK, json.StatusCode);
        using var document = JsonDocument.Parse(await json.Content.ReadAsStringAsync(Ct));
        var paths = document.RootElement.GetProperty("paths").EnumerateObject().Select(p => p.Name).ToList();
        Assert.Contains("/api/v1/items", paths);
        Assert.Contains("/api/v1/invoices/{id}/issue", paths);
        Assert.All(paths, p => Assert.StartsWith("/api/v1/", p, StringComparison.Ordinal));
        Assert.Equal("bearer", document.RootElement.GetProperty("components").GetProperty("securitySchemes").GetProperty("Bearer").GetProperty("scheme").GetString());
        // A visitor who is not signed in reaches the page, its script and the bare address.
        Assert.Equal("api-docs/", bare.Headers.Location?.OriginalString);
        Assert.Equal(HttpStatusCode.OK, viewer.StatusCode);
        Assert.Contains("scalar.js", await viewer.BodyAsync(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, script.StatusCode);
    }

    [Fact]
    public async Task Without_the_setting_outside_development_there_are_no_api_docs()
    {
        // No such page: like any unknown address, a visitor who is not signed in is sent to sign in.
        var visitor = Browser.Open(factory);

        Assert.Equal(HttpStatusCode.Redirect, (await visitor.GetPathAsync("/openapi/v1.json")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await visitor.GetPathAsync("/api-docs")).StatusCode);
    }

    [Fact]
    public async Task Pages_carry_the_browser_protections_and_load_nothing_from_other_sites()
    {
        var browser = Browser.Open(factory);

        var page = await browser.GetPathAsync("/ar/sign-in");
        var html = await page.BodyAsync();
        var font = await browser.GetPathAsync("/fonts/readex-arabic.woff2");

        Assert.Equal("nosniff", page.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("SAMEORIGIN", page.Headers.GetValues("X-Frame-Options").Single());
        Assert.StartsWith("default-src 'self'", page.Headers.GetValues("Content-Security-Policy").Single(), StringComparison.Ordinal);
        Assert.DoesNotContain("https://", html.Replace("https://localhost", "", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, font.StatusCode);
        Assert.Equal("font/woff2", font.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task The_invitation_page_keeps_its_stricter_referrer_rule()
    {
        var page = await Browser.Open(factory).GetPathAsync("/ar/invitations/accept?token=bm90LXJlYWw");

        Assert.Equal("no-referrer", page.Headers.GetValues("Referrer-Policy").Single());
    }
}

using System.Net;
using Rasid.Domain.Tenancy;
using Rasid.IntegrationTests.Infrastructure;
using Xunit;

namespace Rasid.IntegrationTests.Screens;

[Collection(ApiCollection.Name)]
public sealed class ScreenTests(RasidApiFactory factory)
{
    [Fact]
    public async Task Signed_out_visitor_is_sent_to_sign_in_in_the_same_language()
    {
        var browser = Browser.Open(factory);

        var response = await browser.GetPathAsync("/en/warehouses?page=2");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/en/sign-in?ReturnUrl=%2Fen%2Fwarehouses%3Fpage%3D2", response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Api_still_answers_401_not_a_redirect()
    {
        var response = await Browser.Open(factory).GetPathAsync("/api/v1/warehouses");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Arabic_pages_are_rtl_and_english_pages_are_ltr()
    {
        var (browser, _) = await Browser.SignUpAsync(factory);

        var arabic = await browser.HtmlAsync("/ar/warehouses");
        var english = await browser.HtmlAsync("/en/warehouses");

        Assert.Contains("<html lang=\"ar\" dir=\"rtl\">", arabic, StringComparison.Ordinal);
        Assert.Contains("المخازن", arabic, StringComparison.Ordinal);
        Assert.Contains("<html lang=\"en\" dir=\"ltr\">", english, StringComparison.Ordinal);
        Assert.Contains("Warehouses", english, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Language_switch_keeps_the_page()
    {
        var (browser, _) = await Browser.SignUpAsync(factory);

        var html = await browser.HtmlAsync("/ar/warehouses?page=1");

        Assert.Contains("href=\"/en/warehouses?page=1\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Sign_in_cookie_is_http_only_secure_and_same_site_lax()
    {
        var browser = Browser.Open(factory);
        var response = await browser.SubmitAsync("/ar/sign-up", new()
        {
            ["CompanyName"] = "Cookie Check Co",
            ["Country"] = "SaudiArabia",
            ["Email"] = Http.NewEmail(),
            ["Password"] = TestCompany.Password,
        });

        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"), c => c.StartsWith("rasid.auth=", StringComparison.Ordinal));
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=lax", cookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Form_post_without_the_antiforgery_token_is_400_and_saves_nothing()
    {
        var (browser, _) = await Browser.SignUpAsync(factory);

        var response = await browser.PostRawAsync("/ar/warehouses/new", new() { ["Code"] = "CSRF-1", ["Name"] = "x" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.DoesNotContain("CSRF-1", await browser.HtmlAsync("/ar/warehouses"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Wrong_password_and_unknown_email_show_the_same_message()
    {
        var (_, email) = await Browser.SignUpAsync(factory);

        var wrongPassword = await (await Browser.Open(factory).SubmitAsync("/en/sign-in", new() { ["Email"] = email, ["Password"] = "Wrong-pass-1" })).BodyAsync();
        var unknownEmail = await (await Browser.Open(factory).SubmitAsync("/en/sign-in", new() { ["Email"] = Http.NewEmail(), ["Password"] = "Wrong-pass-1" })).BodyAsync();

        Assert.Contains("Email or password is incorrect.", wrongPassword, StringComparison.Ordinal);
        Assert.Contains("Email or password is incorrect.", unknownEmail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Return_url_to_another_site_is_ignored()
    {
        var (_, email) = await Browser.SignUpAsync(factory);
        var browser = Browser.Open(factory);

        var response = await browser.SubmitAsync("/ar/sign-in?ReturnUrl=https%3A%2F%2Fevil.example%2F", new()
        {
            ["Email"] = email,
            ["Password"] = TestCompany.Password,
            ["ReturnUrl"] = "https://evil.example/",
        });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/ar/warehouses", response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Sign_in_cookie_does_not_open_the_api()
    {
        var (browser, _) = await Browser.SignUpAsync(factory);

        var response = await browser.GetPathAsync("/api/v1/warehouses");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Created_warehouse_is_listed_and_a_duplicate_code_shows_a_field_error()
    {
        var (browser, _) = await Browser.SignUpAsync(factory);

        await browser.CreateWarehouseAsync("cai-01", "مخزن القاهرة");
        var duplicate = await browser.SubmitAsync("/ar/warehouses/new", new() { ["Code"] = " CAI-01", ["Name"] = "Another", ["IsActive"] = "true" });

        var list = await browser.HtmlAsync("/ar/warehouses");
        Assert.Contains("CAI-01", list, StringComparison.Ordinal);
        Assert.Contains("مخزن القاهرة", list, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, duplicate.StatusCode);
        Assert.Contains("يوجد مخزن آخر بنفس الكود.", await duplicate.BodyAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Empty_name_shows_a_translated_required_message()
    {
        var (browser, _) = await Browser.SignUpAsync(factory);

        var response = await browser.SubmitAsync("/en/warehouses/new", new() { ["Code"] = "E-1", ["Name"] = "", ["IsActive"] = "true" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Name is required.", await response.BodyAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Another_companys_warehouse_edit_page_is_404()
    {
        var (companyA, _) = await Browser.SignUpAsync(factory);
        var (companyB, _) = await Browser.SignUpAsync(factory);
        var id = await companyA.CreateWarehouseAsync("ISO-1", "Isolated");

        var response = await companyB.GetPathAsync($"/ar/warehouses/{id}/edit");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains("الصفحة غير موجودة", await response.BodyAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Accountant_sees_the_list_without_the_new_button_and_cannot_open_the_form()
    {
        var company = await TestCompany.CreateAsync(factory);
        var email = Http.NewEmail();
        var invited = await company.Owner.PostJsonAsync("/api/v1/invitations", new { email, role = Role.Accountant });
        var url = (await invited.ReadAsync<InvitationBody>()).AcceptUrl;
        var token = url[(url.IndexOf("token=", StringComparison.Ordinal) + "token=".Length)..];
        (await Browser.Open(factory).PostJsonAsync("/api/v1/invitations/accept", new { token, password = TestCompany.Password })).EnsureSuccessStatusCode();
        var accountant = Browser.Open(factory);
        var signedIn = await accountant.SubmitAsync("/ar/sign-in", new() { ["Email"] = email, ["Password"] = TestCompany.Password });
        Assert.Equal(HttpStatusCode.Redirect, signedIn.StatusCode);

        var list = await accountant.HtmlAsync("/ar/warehouses");
        var form = await accountant.GetPathAsync("/ar/warehouses/new");

        Assert.DoesNotContain("/ar/warehouses/new", list, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Redirect, form.StatusCode);
        Assert.StartsWith("/ar/access-denied", form.Headers.Location?.OriginalString, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Saving_over_a_newer_edit_shows_the_latest_values_and_keeps_them()
    {
        var (browser, _) = await Browser.SignUpAsync(factory);
        var id = await browser.CreateWarehouseAsync("VER-1", "First name");
        var editUrl = $"/en/warehouses/{id}/edit";
        var oldVersion = Browser.VersionIn(await browser.HtmlAsync(editUrl));

        var first = await browser.SubmitAsync(editUrl, new() { ["Code"] = "VER-1", ["Name"] = "Second name", ["IsActive"] = "true", ["Version"] = oldVersion });
        var stale = await browser.SubmitAsync(editUrl, new() { ["Code"] = "VER-1", ["Name"] = "Stale name", ["IsActive"] = "true", ["Version"] = oldVersion });

        Assert.Equal(HttpStatusCode.Redirect, first.StatusCode);
        var body = await stale.BodyAsync();
        Assert.Contains("Someone else changed this warehouse", body, StringComparison.Ordinal);
        Assert.Contains("value=\"Second name\"", body, StringComparison.Ordinal);
        Assert.DoesNotContain("Stale name", await browser.HtmlAsync("/en/warehouses"), StringComparison.Ordinal);
    }

    private sealed record InvitationBody(string AcceptUrl, DateTimeOffset ExpiresAtUtc);
}

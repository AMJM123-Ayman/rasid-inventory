using System.Net;
using System.Text.RegularExpressions;
using Rasid.Application.Company;
using Rasid.Application.Invoices;
using Rasid.Application.Items;
using Rasid.Application.Warehouses;
using Rasid.Domain.Tenancy;
using Rasid.Infrastructure.Identity;
using Rasid.IntegrationTests.Infrastructure;
using Rasid.IntegrationTests.Screens;
using Xunit;

namespace Rasid.IntegrationTests.Users;

[Collection(ApiCollection.Name)]
public sealed partial class TeamTests(RasidApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_role_change_ends_the_old_token_and_the_next_one_has_the_new_role()
    {
        var company = await TestCompany.CreateAsync(factory);
        using var member = await company.AddUserAsync(Role.Storekeeper);
        var storekeeper = await MemberAsync(company, Role.Storekeeper);

        var changed = await company.Owner.PutJsonAsync($"/api/v1/users/{storekeeper.UserId}/role", new { role = "Accountant" });

        Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await member.GetPathAsync("/api/v1/items")).StatusCode);
        using var again = await SignInAsync(storekeeper.Email);
        Assert.Equal(HttpStatusCode.OK, (await again.GetPathAsync("/api/v1/invoices")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await again.PostJsonAsync("/api/v1/stock/receipts", new { })).StatusCode);
    }

    [Fact]
    public async Task A_removed_member_is_out_at_once_and_the_owner_cannot_remove_or_demote_themself()
    {
        var company = await TestCompany.CreateAsync(factory);
        using var member = await company.AddUserAsync(Role.Accountant);
        var accountant = await MemberAsync(company, Role.Accountant);
        var owner = await MemberAsync(company, Role.Owner);

        Assert.Equal(HttpStatusCode.NoContent, (await company.Owner.DeleteAsync(new Uri($"/api/v1/users/{accountant.UserId}", UriKind.Relative), Ct)).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await member.GetPathAsync("/api/v1/invoices")).StatusCode);
        var token = await factory.CreateClient().PostJsonAsync("/api/v1/auth/token", new { email = accountant.Email, password = TestCompany.Password });
        Assert.Equal(HttpStatusCode.Unauthorized, token.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await company.Owner.DeleteAsync(new Uri($"/api/v1/users/{owner.UserId}", UriKind.Relative), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await company.Owner.PutJsonAsync($"/api/v1/users/{owner.UserId}/role", new { role = "Storekeeper" })).StatusCode);
        Assert.Single((await TeamAsync(company)).Members);
    }

    [Fact]
    public async Task Nobody_is_made_owner_and_another_companys_member_is_not_found()
    {
        var company = await TestCompany.CreateAsync(factory);
        var other = await TestCompany.CreateAsync(factory);
        using var _ = await other.AddUserAsync(Role.Storekeeper);
        using var mine = await company.AddUserAsync(Role.Storekeeper);
        var theirs = await MemberAsync(other, Role.Storekeeper);
        var my = await MemberAsync(company, Role.Storekeeper);

        Assert.Equal(HttpStatusCode.Conflict, (await company.Owner.PutJsonAsync($"/api/v1/users/{my.UserId}/role", new { role = "Owner" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await company.Owner.PutJsonAsync($"/api/v1/users/{theirs.UserId}/role", new { role = "Accountant" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await company.Owner.DeleteAsync(new Uri($"/api/v1/users/{theirs.UserId}", UriKind.Relative), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await mine.GetPathAsync("/api/v1/users")).StatusCode);
    }

    [Fact]
    public async Task A_revoked_link_stops_working_and_an_email_with_an_account_cannot_be_invited()
    {
        var company = await TestCompany.CreateAsync(factory);
        var other = await TestCompany.CreateAsync(factory);
        var invited = await company.Owner.PostJsonAsync("/api/v1/invitations", new { email = Http.NewEmail(), role = "Storekeeper" });
        var url = (await invited.ReadAsync<InvitationBody>()).AcceptUrl;
        var pending = Assert.Single((await TeamAsync(company)).Pending);

        var revoked = await company.Owner.DeleteAsync(new Uri($"/api/v1/invitations/{pending.Id}", UriKind.Relative), Ct);
        var accept = await factory.CreateClient().PostJsonAsync("/api/v1/invitations/accept", new { token = TokenOf(url), password = TestCompany.Password });
        var otherOwner = await MemberAsync(other, Role.Owner);
        var taken = await company.Owner.PostJsonAsync("/api/v1/invitations", new { email = otherOwner.Email, role = "Accountant" });

        Assert.StartsWith("/en/invitations/accept?token=", url, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NoContent, revoked.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, accept.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, taken.StatusCode);
    }

    [Fact]
    public async Task Screens_invite_accept_change_role_and_remove_follow_on_the_members_next_page()
    {
        var (owner, _) = await Browser.SignUpAsync(factory);
        var email = Http.NewEmail();
        var invited = await owner.SubmitAsync("/ar/users", new() { ["Email"] = email, ["Role"] = "Storekeeper" }, "/ar/users/invite");
        Assert.Equal(HttpStatusCode.Redirect, invited.StatusCode);
        var link = LinkPattern().Match(await owner.HtmlAsync("/ar/users")).Groups[1].Value;
        Assert.Empty(LinkPattern().Matches(await owner.HtmlAsync("/ar/users")));

        var member = Browser.Open(factory);
        var path = new Uri(link).PathAndQuery;
        var page = await member.GetPathAsync(path);
        Assert.Equal("no-referrer", page.Headers.GetValues("Referrer-Policy").Single());
        var joined = await member.SubmitAsync(path, new() { ["Token"] = TokenOf(path), ["Password"] = TestCompany.Password });
        Assert.Equal("/ar/dashboard", joined.Headers.Location?.OriginalString);
        var refused = await member.GetPathAsync("/ar/invoices");
        Assert.StartsWith("/ar/access-denied", refused.Headers.Location?.OriginalString, StringComparison.Ordinal);

        var userId = UserIdPattern().Match(await owner.HtmlAsync("/ar/users")).Groups[1].Value;
        var changed = await owner.SubmitAsync("/ar/users", new() { ["role"] = "Accountant" }, $"/ar/users/{userId}/role");
        Assert.Equal(HttpStatusCode.Redirect, changed.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await member.GetPathAsync("/ar/invoices")).StatusCode);

        var removed = await owner.SubmitAsync("/ar/users", [], $"/ar/users/{userId}/remove");
        Assert.Equal(HttpStatusCode.Redirect, removed.StatusCode);
        var after = await member.GetPathAsync("/ar/dashboard");
        Assert.Equal(HttpStatusCode.Redirect, after.StatusCode);
        Assert.StartsWith("/ar/sign-in", after.Headers.Location?.OriginalString, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_used_or_made_up_link_shows_the_not_valid_page()
    {
        var html = await Browser.Open(factory).HtmlAsync("/ar/invitations/accept?token=bm90LWEtcmVhbC10b2tlbi1hdC1hbGwtMTIzNDU2Nzg5MA");

        Assert.Contains("رابط الدعوة غير صالح", html, StringComparison.Ordinal);
        Assert.DoesNotContain("name=\"Password\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_new_vat_rate_applies_to_the_next_invoice_only_and_the_new_name_shows_at_once()
    {
        var company = await TestCompany.CreateAsync(factory);
        var (warehouse, item) = await StockAsync(company.Owner);
        var before = await IssueAsync(company.Owner, warehouse, item);

        var saved = await company.Owner.PutJsonAsync("/api/v1/company", new { name = "شركة النور الجديدة", vatRate = 15m, defaultLanguage = "ar" });
        var after = await IssueAsync(company.Owner, warehouse, item);
        var first = await (await company.Owner.GetPathAsync($"/api/v1/invoices/{before.Id}")).ReadAsync<InvoiceDto>();

        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        Assert.Equal(14m, first.VatRate);
        Assert.Equal(15m, after.VatRate);
        var settings = await (await company.Owner.GetPathAsync("/api/v1/company")).ReadAsync<CompanyDto>();
        Assert.Equal("شركة النور الجديدة", settings.Name);
        Assert.Equal("EGP", settings.Currency);
        Assert.Equal(HttpStatusCode.BadRequest, (await company.Owner.PutJsonAsync("/api/v1/company", new { name = "x", vatRate = 101m, defaultLanguage = "ar" })).StatusCode);
        using var accountant = await company.AddUserAsync(Role.Accountant);
        Assert.Equal(HttpStatusCode.Forbidden, (await accountant.GetPathAsync("/api/v1/company")).StatusCode);
    }

    [Fact]
    public async Task Renaming_the_company_on_the_screen_changes_the_menu_on_the_next_page()
    {
        var (owner, _) = await Browser.SignUpAsync(factory);

        var saved = await owner.SubmitAsync("/ar/settings", new() { ["Name"] = "مؤسسة الأمل", ["VatRate"] = "14", ["DefaultLanguage"] = "en" });
        var html = await owner.HtmlAsync("/ar/dashboard");

        Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);
        Assert.Contains("<bdi>مؤسسة الأمل</bdi>", html, StringComparison.Ordinal);
    }

    private async Task<HttpClient> SignInAsync(string email)
    {
        var client = factory.CreateClient();
        var token = await client.PostJsonAsync("/api/v1/auth/token", new { email, password = TestCompany.Password });
        client.UseToken((await token.ReadAsync<TokenBody>()).AccessToken);
        return client;
    }

    private static async Task<TeamDto> TeamAsync(TestCompany company) =>
        await (await company.Owner.GetPathAsync("/api/v1/users")).ReadAsync<TeamDto>();

    private static async Task<MemberDto> MemberAsync(TestCompany company, Role role) =>
        (await TeamAsync(company)).Members.Single(m => m.Role == role);

    private static async Task<(Guid Warehouse, Guid Item)> StockAsync(HttpClient owner)
    {
        var warehouse = (await (await owner.PostJsonAsync("/api/v1/warehouses", new { code = "CAI", name = "القاهرة" })).ReadAsync<WarehouseDto>()).Id;
        var item = (await (await owner.PostJsonAsync("/api/v1/items", new { sku = "OIL-5W30", nameAr = "زيت محرك", unit = "Piece", salePrice = 950m, reorderLevel = 5m })).ReadAsync<ItemDto>()).Id;
        (await owner.PostJsonAsync("/api/v1/stock/receipts", new { warehouseId = warehouse, itemId = item, quantity = 10m })).EnsureSuccessStatusCode();
        return (warehouse, item);
    }

    private static async Task<InvoiceDto> IssueAsync(HttpClient owner, Guid warehouse, Guid item)
    {
        var draft = await (await owner.PostJsonAsync("/api/v1/invoices", new
        {
            warehouseId = warehouse,
            lines = new[] { new { itemId = item, quantity = 1m, unitPrice = 950m } },
        })).ReadAsync<InvoiceDto>();
        (await owner.PostJsonAsync($"/api/v1/invoices/{draft.Id}/issue", new { })).EnsureSuccessStatusCode();
        return await (await owner.GetPathAsync($"/api/v1/invoices/{draft.Id}")).ReadAsync<InvoiceDto>();
    }

    private static string TokenOf(string url) => Uri.UnescapeDataString(url[(url.IndexOf("token=", StringComparison.Ordinal) + "token=".Length)..]);

    [GeneratedRegex("id=\"invite-link\" class=\"link-box\" type=\"text\" dir=\"ltr\" value=\"([^\"]+)\"")]
    private static partial Regex LinkPattern();

    [GeneratedRegex("/ar/users/([0-9a-f-]{36})/role")]
    private static partial Regex UserIdPattern();

    private sealed record InvitationBody(string AcceptUrl, DateTimeOffset ExpiresAtUtc);
}

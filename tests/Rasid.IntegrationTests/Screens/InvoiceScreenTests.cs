using System.Net;
using System.Text.RegularExpressions;
using Rasid.Domain.Tenancy;
using Rasid.IntegrationTests.Infrastructure;
using Xunit;

namespace Rasid.IntegrationTests.Screens;

[Collection(ApiCollection.Name)]
public sealed partial class InvoiceScreenTests(RasidApiFactory factory)
{
    [Fact]
    public async Task Customer_is_added_through_the_form_and_found_by_phone()
    {
        var (browser, _) = await Browser.SignUpAsync(factory);

        var saved = await browser.SubmitAsync("/ar/customers/new", new() { ["Name"] = "ورشة الأمل", ["Phone"] = "01001234567", ["TaxNumber"] = "", ["IsActive"] = "true" });

        Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);
        Assert.Contains("ورشة الأمل", await browser.HtmlAsync("/ar/customers?q=1234"), StringComparison.Ordinal);
        Assert.DoesNotContain("ورشة الأمل", await browser.HtmlAsync("/ar/customers?q=9999"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Add_line_keeps_what_was_typed_and_saves_nothing()
    {
        var (browser, _) = await Browser.SignUpAsync(factory);
        var (warehouse, item) = await SetUpAsync(browser, "10");

        var response = await browser.SubmitAsync("/ar/invoices/new", Draft(warehouse, item, "2", act: "add"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.BodyAsync();
        Assert.Contains("name=\"Lines[3].ItemId\"", html, StringComparison.Ordinal);
        Assert.Contains("value=\"2\"", html, StringComparison.Ordinal);
        Assert.Contains("لا توجد فواتير بعد", await browser.HtmlAsync("/ar/invoices"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Draft_takes_the_item_price_then_issue_numbers_it_and_takes_the_stock()
    {
        var (browser, _) = await Browser.SignUpAsync(factory);
        var (warehouse, item) = await SetUpAsync(browser, "10");

        var saved = await browser.SubmitAsync("/ar/invoices/new", Draft(warehouse, item, "3"));
        Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);
        var url = saved.Headers.Location!.OriginalString;
        var draft = await browser.HtmlAsync(url);
        Assert.Contains("عميل نقدي", draft, StringComparison.Ordinal);
        Assert.Contains("300.00", draft, StringComparison.Ordinal);
        Assert.Contains("36.84", draft, StringComparison.Ordinal);

        var issued = await browser.PostRawAsync($"{url}/issue", new() { ["__RequestVerificationToken"] = Browser.TokenIn(draft), ["version"] = IssueVersion().Match(draft).Groups[1].Value });

        Assert.Equal(HttpStatusCode.Redirect, issued.StatusCode);
        var page = await browser.HtmlAsync(url);
        Assert.Matches(@"INV-\d{4}-0001", page);
        Assert.Contains("صادرة", page, StringComparison.Ordinal);
        Assert.Contains("qty ok\">7</span>", await browser.HtmlAsync("/ar/stock"), StringComparison.Ordinal);
        var pdf = await browser.GetPathAsync($"{url}/pdf");
        Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
        Assert.Equal("%PDF"u8.ToArray(), (await pdf.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken))[..4]);
    }

    [Fact]
    public async Task Issuing_more_than_is_in_stock_names_the_line_and_keeps_the_draft()
    {
        var (browser, _) = await Browser.SignUpAsync(factory);
        var (warehouse, item) = await SetUpAsync(browser, "2");
        var url = (await browser.SubmitAsync("/ar/invoices/new", Draft(warehouse, item, "5"))).Headers.Location!.OriginalString;
        var draft = await browser.HtmlAsync(url);

        await browser.PostRawAsync($"{url}/issue", new() { ["__RequestVerificationToken"] = Browser.TokenIn(draft), ["version"] = IssueVersion().Match(draft).Groups[1].Value });

        var page = await browser.HtmlAsync(url);
        Assert.Contains("البند 1: المتاح 2 فقط", page, StringComparison.Ordinal);
        Assert.Contains("مسودة", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cancel_needs_a_reason_then_puts_the_stock_back()
    {
        var (browser, _) = await Browser.SignUpAsync(factory);
        var (warehouse, item) = await SetUpAsync(browser, "10");
        var url = (await browser.SubmitAsync("/ar/invoices/new", Draft(warehouse, item, "4"))).Headers.Location!.OriginalString;
        var draft = await browser.HtmlAsync(url);
        await browser.PostRawAsync($"{url}/issue", new() { ["__RequestVerificationToken"] = Browser.TokenIn(draft), ["version"] = IssueVersion().Match(draft).Groups[1].Value });
        var issued = await browser.HtmlAsync(url);

        var noReason = await browser.PostRawAsync($"{url}/cancel", new() { ["__RequestVerificationToken"] = Browser.TokenIn(issued), ["Version"] = Browser.VersionIn(issued), ["Reason"] = "" });
        var withReason = await browser.PostRawAsync($"{url}/cancel", new() { ["__RequestVerificationToken"] = Browser.TokenIn(issued), ["Version"] = Browser.VersionIn(issued), ["Reason"] = "رجع البضاعة" });

        Assert.Equal(HttpStatusCode.OK, noReason.StatusCode);
        Assert.Contains("حقل سبب الإلغاء مطلوب", await noReason.BodyAsync(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Redirect, withReason.StatusCode);
        var page = await browser.HtmlAsync(url);
        Assert.Contains("ملغاة", page, StringComparison.Ordinal);
        Assert.Contains("رجع البضاعة", page, StringComparison.Ordinal);
        Assert.Contains("qty ok\">10</span>", await browser.HtmlAsync("/ar/stock"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Dashboard_shows_todays_sales_and_what_to_reorder()
    {
        var (browser, _) = await Browser.SignUpAsync(factory);
        var (warehouse, item) = await SetUpAsync(browser, "3");
        // Selling all three leaves the shelf empty, so the item also shows up as needing a reorder.
        var url = (await browser.SubmitAsync("/ar/invoices/new", Draft(warehouse, item, "3"))).Headers.Location!.OriginalString;
        var draft = await browser.HtmlAsync(url);
        await browser.PostRawAsync($"{url}/issue", new() { ["__RequestVerificationToken"] = Browser.TokenIn(draft), ["version"] = IssueVersion().Match(draft).Groups[1].Value });

        var html = await browser.HtmlAsync("/ar/dashboard");

        Assert.Contains("مبيعات اليوم", html, StringComparison.Ordinal);
        Assert.Contains("300.00", html, StringComparison.Ordinal);
        Assert.Contains("1 فاتورة صادرة", html, StringComparison.Ordinal);
        Assert.Contains($"/ar/stock/receipt?warehouseId={warehouse}&amp;itemId={item}", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Storekeeper_has_no_sales_menu_and_is_turned_away()
    {
        var company = await TestCompany.CreateAsync(factory);
        var email = Http.NewEmail();
        var invited = await company.Owner.PostJsonAsync("/api/v1/invitations", new { email, role = Role.Storekeeper });
        var url = (await invited.ReadAsync<InvitationBody>()).AcceptUrl;
        var token = url[(url.IndexOf("token=", StringComparison.Ordinal) + "token=".Length)..];
        (await Browser.Open(factory).PostJsonAsync("/api/v1/invitations/accept", new { token, password = TestCompany.Password })).EnsureSuccessStatusCode();
        var storekeeper = Browser.Open(factory);
        await storekeeper.SubmitAsync("/ar/sign-in", new() { ["Email"] = email, ["Password"] = TestCompany.Password });

        var stock = await storekeeper.HtmlAsync("/ar/stock");
        var invoices = await storekeeper.GetPathAsync("/ar/invoices");
        var customers = await storekeeper.GetPathAsync("/ar/customers");

        Assert.DoesNotContain("/ar/invoices", stock, StringComparison.Ordinal);
        var dashboard = await storekeeper.HtmlAsync("/ar/dashboard");
        Assert.DoesNotContain("مبيعات اليوم", dashboard, StringComparison.Ordinal);
        Assert.Contains("محتاج طلب شراء", dashboard, StringComparison.Ordinal);
        Assert.StartsWith("/ar/access-denied", invoices.Headers.Location?.OriginalString, StringComparison.Ordinal);
        Assert.StartsWith("/ar/access-denied", customers.Headers.Location?.OriginalString, StringComparison.Ordinal);
    }

    private static Dictionary<string, string> Draft(Guid warehouse, Guid item, string quantity, string act = "save") => new()
    {
        ["CustomerId"] = "",
        ["WarehouseId"] = warehouse.ToString(),
        ["Lines[0].ItemId"] = item.ToString(),
        ["Lines[0].Quantity"] = quantity,
        ["Lines[0].UnitPrice"] = "",
        ["Lines[1].ItemId"] = "",
        ["Lines[1].Quantity"] = "",
        ["Lines[1].UnitPrice"] = "",
        ["Lines[2].ItemId"] = "",
        ["Lines[2].Quantity"] = "",
        ["Lines[2].UnitPrice"] = "",
        ["act"] = act,
    };

    private static async Task<(Guid Warehouse, Guid Item)> SetUpAsync(HttpClient browser, string quantity)
    {
        var warehouse = await browser.CreateWarehouseAsync("CAI", "مخزن القاهرة");
        var created = await browser.SubmitAsync("/ar/items/new", new()
        {
            ["Sku"] = "FLT-014",
            ["NameAr"] = "فلتر هواء",
            ["NameEn"] = "",
            ["Unit"] = "Piece",
            ["SalePrice"] = "100",
            ["ReorderLevel"] = "0",
            ["IsActive"] = "true",
        });
        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);
        var item = Guid.Parse(ItemLink().Match(await browser.HtmlAsync("/ar/items")).Groups[1].Value);
        var received = await browser.SubmitAsync("/ar/stock/receipt", new() { ["WarehouseId"] = warehouse.ToString(), ["ItemId"] = item.ToString(), ["Quantity"] = quantity });
        Assert.Equal(HttpStatusCode.Redirect, received.StatusCode);
        return (warehouse, item);
    }

    private sealed record InvitationBody(string AcceptUrl, DateTimeOffset ExpiresAtUtc);

    [GeneratedRegex("/items/([0-9a-f-]{36})/edit")]
    private static partial Regex ItemLink();

    [GeneratedRegex("name=\"version\" value=\"([^\"]*)\"")]
    private static partial Regex IssueVersion();
}

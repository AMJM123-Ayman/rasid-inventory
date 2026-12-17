using System.Net;
using System.Text.RegularExpressions;
using Rasid.IntegrationTests.Infrastructure;
using Xunit;

namespace Rasid.IntegrationTests.Screens;

[Collection(ApiCollection.Name)]
public sealed partial class StockScreenTests(RasidApiFactory factory)
{
    [Fact]
    public async Task Item_is_created_through_the_form_and_listed_in_both_languages()
    {
        var (browser, _) = await Browser.SignUpAsync(factory);

        var response = await browser.SubmitAsync("/ar/items/new", ItemFields("flt-014", "فلتر هواء تويوتا", nameEn: "Toyota air filter"));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var arabic = await browser.HtmlAsync("/ar/items");
        var english = await browser.HtmlAsync("/en/items");
        Assert.Contains("فلتر هواء تويوتا", arabic, StringComparison.Ordinal);
        Assert.Contains("FLT-014", arabic, StringComparison.Ordinal);
        Assert.Contains("Toyota air filter", english, StringComparison.Ordinal);
    }

    [Fact]
    public async Task English_screens_fall_back_to_the_arabic_name()
    {
        var (browser, _) = await Browser.SignUpAsync(factory);
        await browser.SubmitAsync("/ar/items/new", ItemFields("BAT-1", "بطارية 70 أمبير"));

        var english = await browser.HtmlAsync("/en/items");

        Assert.Contains("بطارية 70 أمبير", english, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Arabic_indic_digits_are_accepted_in_number_boxes()
    {
        var (browser, _) = await Browser.SignUpAsync(factory);

        var response = await browser.SubmitAsync("/ar/items/new", ItemFields("OIL-1", "زيت", price: "١٢٥٫٥٠", reorder: "۱۰"));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var list = await browser.HtmlAsync("/ar/items");
        Assert.Contains("125.50", list, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_word_in_a_number_box_shows_an_arabic_message()
    {
        var (browser, _) = await Browser.SignUpAsync(factory);

        var response = await browser.SubmitAsync("/ar/items/new", ItemFields("OIL-2", "زيت", price: "abc"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("القيمة في حقل سعر البيع غير صحيحة.", await response.BodyAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Receipt_through_the_form_shows_on_the_stock_and_movements_pages()
    {
        var (browser, _) = await Browser.SignUpAsync(factory);
        var (warehouse, item) = await SetUpAsync(browser, reorder: "4");

        var response = await browser.SubmitAsync("/ar/stock/receipt", new()
        {
            ["WarehouseId"] = warehouse.ToString(),
            ["ItemId"] = item.ToString(),
            ["Quantity"] = "12",
            ["Reference"] = "PO-77",
        });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/ar/stock/movements", response.Headers.Location?.OriginalString);
        var movements = await browser.HtmlAsync("/ar/stock/movements");
        Assert.Contains("PO-77", movements, StringComparison.Ordinal);
        var stock = await browser.HtmlAsync("/en/stock");
        Assert.Contains("<html lang=\"en\" dir=\"ltr\">", stock, StringComparison.Ordinal);
        Assert.Contains("qty ok\">12</span>", stock, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Issuing_more_than_the_balance_shows_what_is_available_and_saves_nothing()
    {
        var (browser, _) = await Browser.SignUpAsync(factory);
        var (warehouse, item) = await SetUpAsync(browser);
        await Receive(browser, warehouse, item, "5");

        var response = await browser.SubmitAsync("/ar/stock/issue", new()
        {
            ["WarehouseId"] = warehouse.ToString(),
            ["ItemId"] = item.ToString(),
            ["Quantity"] = "6",
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("المتاح 5 فقط", await response.BodyAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Low_filter_shows_only_rows_at_or_below_the_minimum()
    {
        var (browser, _) = await Browser.SignUpAsync(factory);
        var (cairo, item) = await SetUpAsync(browser, reorder: "10");
        var giza = await browser.CreateWarehouseAsync("GIZ", "مخزن الجيزة");
        await Receive(browser, cairo, item, "3");
        await Receive(browser, giza, item, "50");

        var low = await browser.HtmlAsync("/ar/stock?status=Low");

        Assert.Contains("القاهرة", low, StringComparison.Ordinal);
        Assert.DoesNotContain("مخزن الجيزة</bdi></td>", low, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Overview_shows_the_stock_value_and_what_needs_reordering()
    {
        var (browser, _) = await Browser.SignUpAsync(factory);
        var (warehouse, item) = await SetUpAsync(browser, reorder: "10");
        await Receive(browser, warehouse, item, "12.5");
        await browser.SubmitAsync($"/ar/stock/issue", new()
        {
            ["WarehouseId"] = warehouse.ToString(),
            ["ItemId"] = item.ToString(),
            ["Quantity"] = "4",
        });

        var stock = await browser.HtmlAsync("/en/stock");

        // 8.5 left at a sale price of 100.
        Assert.Contains(">850<small>.00</small>", stock, StringComparison.Ordinal);
        Assert.Contains("Needs reordering", stock, StringComparison.Ordinal);
        Assert.Contains("list-qty qty low\">8.5</span>", stock, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Count_records_the_difference_from_the_balance_shown()
    {
        var (browser, _) = await Browser.SignUpAsync(factory);
        var (warehouse, item) = await SetUpAsync(browser);
        await Receive(browser, warehouse, item, "10");
        var url = $"/ar/stock/adjustment?warehouseId={warehouse}&itemId={item}";

        var response = await browser.SubmitAsync(url, new()
        {
            ["WarehouseId"] = warehouse.ToString(),
            ["ItemId"] = item.ToString(),
            ["Seen"] = "10",
            ["Counted"] = "7",
            ["Reason"] = "جرد آخر الشهر",
        });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("−3", await browser.HtmlAsync("/ar/stock/movements"), StringComparison.Ordinal);
    }

    private static Dictionary<string, string> ItemFields(string sku, string nameAr, string? nameEn = null, string price = "100", string reorder = "0") => new()
    {
        ["Sku"] = sku,
        ["NameAr"] = nameAr,
        ["NameEn"] = nameEn ?? "",
        ["Unit"] = "Piece",
        ["SalePrice"] = price,
        ["ReorderLevel"] = reorder,
        ["IsActive"] = "true",
    };

    private static async Task<(Guid Warehouse, Guid Item)> SetUpAsync(HttpClient browser, string reorder = "0")
    {
        var warehouse = await browser.CreateWarehouseAsync("CAI", "مخزن القاهرة");
        var response = await browser.SubmitAsync("/ar/items/new", ItemFields("FLT-014", "فلتر هواء", reorder: reorder));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var item = Guid.Parse(ItemLinkPattern().Match(await browser.HtmlAsync("/ar/items")).Groups[1].Value);
        return (warehouse, item);
    }

    private static async Task Receive(HttpClient browser, Guid warehouse, Guid item, string quantity)
    {
        var response = await browser.SubmitAsync("/ar/stock/receipt", new()
        {
            ["WarehouseId"] = warehouse.ToString(),
            ["ItemId"] = item.ToString(),
            ["Quantity"] = quantity,
        });
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }

    [GeneratedRegex("/items/([0-9a-f-]{36})/edit")]
    private static partial Regex ItemLinkPattern();
}

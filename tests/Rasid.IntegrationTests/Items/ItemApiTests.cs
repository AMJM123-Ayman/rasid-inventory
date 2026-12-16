using System.Net;
using Rasid.Application.Common;
using Rasid.Application.Items;
using Rasid.Domain.Tenancy;
using Rasid.IntegrationTests.Infrastructure;
using Xunit;

namespace Rasid.IntegrationTests.Items;

[Collection(ApiCollection.Name)]
public sealed class ItemApiTests(RasidApiFactory factory)
{
    private const string Url = "/api/v1/items";

    private static object NewItem(string sku = "oil-5w30", string nameAr = "زيت محرك 5W-30 (4 لتر)", decimal price = 950.50m) =>
        new { sku, nameAr, nameEn = "Engine oil 5W-30 (4 L)", unit = "Piece", salePrice = price, reorderLevel = 20m };

    [Fact]
    public async Task Owner_creates_an_item_and_reads_it_back()
    {
        var company = await TestCompany.CreateAsync(factory);

        var created = await company.Owner.PostJsonAsync(Url, NewItem());

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var item = await (await company.Owner.GetPathAsync(created.Headers.Location!.PathAndQuery)).ReadAsync<ItemDto>();
        Assert.Equal("OIL-5W30", item.Sku);
        Assert.Equal("زيت محرك 5W-30 (4 لتر)", item.NameAr);
        Assert.Equal(950.50m, item.SalePrice);
        Assert.Equal(20m, item.ReorderLevel);
    }

    [Fact]
    public async Task Search_finds_items_by_arabic_name_or_sku()
    {
        var company = await TestCompany.CreateAsync(factory);
        await company.Owner.PostJsonAsync(Url, NewItem("FLT-014", "فلتر هواء تويوتا"));
        await company.Owner.PostJsonAsync(Url, NewItem("BAT-102", "بطارية 70 أمبير"));

        var byName = await (await company.Owner.GetPathAsync($"{Url}?q={Uri.EscapeDataString("فلتر")}")).ReadAsync<PagedResult<ItemDto>>();
        var bySku = await (await company.Owner.GetPathAsync($"{Url}?q=bat")).ReadAsync<PagedResult<ItemDto>>();

        Assert.Equal("FLT-014", Assert.Single(byName.Items).Sku);
        Assert.Equal("BAT-102", Assert.Single(bySku.Items).Sku);
    }

    [Fact]
    public async Task Duplicate_sku_in_the_same_company_is_409()
    {
        var company = await TestCompany.CreateAsync(factory);
        await company.Owner.PostJsonAsync(Url, NewItem("dup-1"));

        var second = await company.Owner.PostJsonAsync(Url, NewItem(" DUP-1"));

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
    }

    [Fact]
    public async Task Another_companys_item_is_404()
    {
        var (a, b) = (await TestCompany.CreateAsync(factory), await TestCompany.CreateAsync(factory));
        var id = (await (await b.Owner.PostJsonAsync(Url, NewItem())).ReadAsync<ItemDto>()).Id;

        Assert.Equal(HttpStatusCode.NotFound, (await a.Owner.GetPathAsync($"{Url}/{id}")).StatusCode);
        Assert.Empty((await (await a.Owner.GetPathAsync(Url)).ReadAsync<PagedResult<ItemDto>>()).Items);
    }

    [Fact]
    public async Task Accountant_can_read_items_but_not_create_them()
    {
        var company = await TestCompany.CreateAsync(factory);
        using var accountant = await company.AddUserAsync(Role.Accountant);

        Assert.Equal(HttpStatusCode.OK, (await accountant.GetPathAsync(Url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await accountant.PostJsonAsync(Url, NewItem())).StatusCode);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(10.005)]
    public async Task Negative_price_or_a_third_decimal_is_400(decimal price)
    {
        var company = await TestCompany.CreateAsync(factory);

        var response = await company.Owner.PostJsonAsync(Url, NewItem(price: price));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("SalePrice", (await response.ReadAsync<ProblemBody>()).Errors!.Keys);
    }

    [Fact]
    public async Task Edit_based_on_an_old_version_is_409()
    {
        var company = await TestCompany.CreateAsync(factory);
        var item = await (await company.Owner.PostJsonAsync(Url, NewItem())).ReadAsync<ItemDto>();
        var edit = new { item.Sku, item.NameAr, nameEn = "Renamed", unit = "Piece", salePrice = 10m, reorderLevel = 1m, version = item.Version };

        var first = await company.Owner.PutJsonAsync($"{Url}/{item.Id}", edit);
        var second = await company.Owner.PutJsonAsync($"{Url}/{item.Id}", edit with { });

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
    }
}

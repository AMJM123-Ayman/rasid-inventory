using System.Net;
using Mizan.Application.Common;
using Mizan.Application.Warehouses;
using Mizan.Domain.Tenancy;
using Mizan.IntegrationTests.Infrastructure;
using Xunit;

namespace Mizan.IntegrationTests.Warehouses;

[Collection(ApiCollection.Name)]
public sealed class WarehouseApiTests(MizanApiFactory factory)
{
    private const string Url = "/api/v1/warehouses";

    // A well-formed row version that matches nothing.
    private const string AnyVersion = "AAAAAAAAB9A=";

    [Fact]
    public async Task Owner_creates_and_reads_a_warehouse()
    {
        var company = await TestCompany.CreateAsync(factory);

        var created = await company.Owner.PostJsonAsync(Url, new { code = "wh-main", name = "Main store" });

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var read = await company.Owner.GetPathAsync(created.Headers.Location!.PathAndQuery);
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        var warehouse = await read.ReadAsync<WarehouseDto>();
        Assert.Equal("WH-MAIN", warehouse.Code);
        Assert.True(warehouse.IsActive);
    }

    [Fact]
    public async Task Another_companys_warehouse_is_404_on_get_and_put()
    {
        var (a, b) = (await TestCompany.CreateAsync(factory), await TestCompany.CreateAsync(factory));
        var id = (await (await b.Owner.PostJsonAsync(Url, new { code = "B-1", name = "B store" })).ReadAsync<WarehouseDto>()).Id;

        Assert.Equal(HttpStatusCode.NotFound, (await a.Owner.GetPathAsync($"{Url}/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await a.Owner.PutJsonAsync($"{Url}/{id}", new { code = "B-1", name = "Mine now", version = AnyVersion })).StatusCode);

        var stillB = await (await b.Owner.GetPathAsync($"{Url}/{id}")).ReadAsync<WarehouseDto>();
        Assert.Equal("B store", stillB.Name);
    }

    [Fact]
    public async Task Not_signed_in_is_401()
    {
        using var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetPathAsync(Url)).StatusCode);
    }

    [Fact]
    public async Task Accountant_can_list_but_not_create()
    {
        var company = await TestCompany.CreateAsync(factory);
        using var accountant = await company.AddUserAsync(Role.Accountant);

        Assert.Equal(HttpStatusCode.OK, (await accountant.GetPathAsync(Url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await accountant.PostJsonAsync(Url, new { code = "X", name = "X" })).StatusCode);
    }

    [Fact]
    public async Task Storekeeper_can_create()
    {
        var company = await TestCompany.CreateAsync(factory);
        using var storekeeper = await company.AddUserAsync(Role.Storekeeper);

        Assert.Equal(HttpStatusCode.Created, (await storekeeper.PostJsonAsync(Url, new { code = "SK-1", name = "Back room" })).StatusCode);
    }

    [Fact]
    public async Task Duplicate_code_in_same_company_is_409()
    {
        var company = await TestCompany.CreateAsync(factory);
        await company.Owner.PostJsonAsync(Url, new { code = "wh-1", name = "First" });

        var second = await company.Owner.PostJsonAsync(Url, new { code = " WH-1", name = "Second" });

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
    }

    [Fact]
    public async Task Renaming_to_an_existing_code_is_409()
    {
        var company = await TestCompany.CreateAsync(factory);
        await company.Owner.PostJsonAsync(Url, new { code = "ONE", name = "One" });
        var two = await (await company.Owner.PostJsonAsync(Url, new { code = "TWO", name = "Two" })).ReadAsync<WarehouseDto>();

        var response = await company.Owner.PutJsonAsync($"{Url}/{two.Id}", new { code = "one", name = "Two", version = two.Version });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Same_code_in_another_company_is_allowed()
    {
        var (a, b) = (await TestCompany.CreateAsync(factory), await TestCompany.CreateAsync(factory));
        await a.Owner.PostJsonAsync(Url, new { code = "SHARED", name = "A" });

        Assert.Equal(HttpStatusCode.Created, (await b.Owner.PostJsonAsync(Url, new { code = "SHARED", name = "B" })).StatusCode);
    }

    [Fact]
    public async Task Arabic_name_round_trips()
    {
        var company = await TestCompany.CreateAsync(factory);
        var created = await company.Owner.PostJsonAsync(Url, new { code = "AR-1", name = "المخزن الرئيسي" });

        var read = await (await company.Owner.GetPathAsync(created.Headers.Location!.PathAndQuery)).ReadAsync<WarehouseDto>();

        Assert.Equal("المخزن الرئيسي", read.Name);
    }

    [Fact]
    public async Task Empty_name_is_400_problem_with_field_error()
    {
        var company = await TestCompany.CreateAsync(factory);

        var response = await company.Owner.PostJsonAsync(Url, new { code = "E-1", name = "   " });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.ReadAsync<ProblemBody>();
        Assert.Contains(problem.Errors!.Keys, k => k.Equals("name", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Deactivating_keeps_the_warehouse()
    {
        var company = await TestCompany.CreateAsync(factory);
        var wh = await (await company.Owner.PostJsonAsync(Url, new { code = "OLD", name = "Old store" })).ReadAsync<WarehouseDto>();

        var updated = await (await company.Owner.PutJsonAsync($"{Url}/{wh.Id}", new { code = "OLD", name = "Old store", isActive = false, version = wh.Version })).ReadAsync<WarehouseDto>();

        Assert.False(updated.IsActive);
        Assert.Equal(HttpStatusCode.OK, (await company.Owner.GetPathAsync($"{Url}/{wh.Id}")).StatusCode);
    }

    [Fact]
    public async Task Page_size_over_100_is_clamped()
    {
        var company = await TestCompany.CreateAsync(factory);

        var page = await (await company.Owner.GetPathAsync($"{Url}?pageSize=500")).ReadAsync<PagedResult<WarehouseDto>>();

        Assert.Equal(100, page.PageSize);
    }

    [Fact]
    public async Task List_is_ordered_by_code_and_paged()
    {
        var company = await TestCompany.CreateAsync(factory);
        foreach (var code in new[] { "C", "A", "B" })
        {
            await company.Owner.PostJsonAsync(Url, new { code, name = "Store " + code });
        }

        var first = await (await company.Owner.GetPathAsync($"{Url}?page=1&pageSize=2")).ReadAsync<PagedResult<WarehouseDto>>();
        var second = await (await company.Owner.GetPathAsync($"{Url}?page=2&pageSize=2")).ReadAsync<PagedResult<WarehouseDto>>();

        Assert.Equal(["A", "B"], first.Items.Select(w => w.Code));
        Assert.Equal(["C"], second.Items.Select(w => w.Code));
        Assert.Equal(3, first.Total);
    }

    [Fact]
    public async Task Edit_based_on_an_old_version_is_409_and_keeps_the_newer_edit()
    {
        var company = await TestCompany.CreateAsync(factory);
        var read = await (await company.Owner.PostJsonAsync(Url, new { code = "V-1", name = "Original" })).ReadAsync<WarehouseDto>();
        var first = await company.Owner.PutJsonAsync($"{Url}/{read.Id}", new { code = "V-1", name = "First edit", version = read.Version });
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        var second = await company.Owner.PutJsonAsync($"{Url}/{read.Id}", new { code = "V-1", name = "Second edit", version = read.Version });

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        var now = await (await company.Owner.GetPathAsync($"{Url}/{read.Id}")).ReadAsync<WarehouseDto>();
        Assert.Equal("First edit", now.Name);
    }

    [Fact]
    public async Task Edit_without_a_version_is_400()
    {
        var company = await TestCompany.CreateAsync(factory);
        var wh = await (await company.Owner.PostJsonAsync(Url, new { code = "NV-1", name = "No version" })).ReadAsync<WarehouseDto>();

        var response = await company.Owner.PutJsonAsync($"{Url}/{wh.Id}", new { code = "NV-1", name = "Changed" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}

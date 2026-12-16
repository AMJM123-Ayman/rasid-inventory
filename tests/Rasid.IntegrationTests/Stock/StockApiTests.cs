using System.Net;
using Microsoft.Data.SqlClient;
using Rasid.Application.Common;
using Rasid.Application.Items;
using Rasid.Application.Stock;
using Rasid.Application.Warehouses;
using Rasid.Domain.Tenancy;
using Rasid.IntegrationTests.Infrastructure;
using Xunit;

namespace Rasid.IntegrationTests.Stock;

[Collection(ApiCollection.Name)]
public sealed class StockApiTests(RasidApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Receipt_raises_the_balance_and_is_listed_as_a_movement()
    {
        var s = await SetUpAsync();

        var response = await s.Owner.PostJsonAsync("/api/v1/stock/receipts", new { warehouseId = s.Cairo, itemId = s.Item, quantity = 12.5m, reference = "PO-77" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(12.5m, await BalanceAsync(s, s.Cairo));
        var movement = Assert.Single((await (await s.Owner.GetPathAsync("/api/v1/stock/movements")).ReadAsync<PagedResult<MovementRow>>()).Items);
        Assert.Equal(12.5m, movement.Quantity);
        Assert.Equal("PO-77", movement.Reference);
    }

    [Fact]
    public async Task Issue_over_the_balance_is_409_and_changes_nothing()
    {
        var s = await SetUpAsync(cairo: 5);

        var response = await Issue(s, s.Cairo, 6);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(5m, await BalanceAsync(s, s.Cairo));
        Assert.Single((await (await s.Owner.GetPathAsync("/api/v1/stock/movements")).ReadAsync<PagedResult<MovementRow>>()).Items);
    }

    [Fact]
    public async Task Two_takes_of_3_from_5_at_the_same_moment_one_succeeds_and_the_balance_is_2()
    {
        var s = await SetUpAsync(cairo: 5);

        var results = await Task.WhenAll(Issue(s, s.Cairo, 3), Issue(s, s.Cairo, 3));

        Assert.Single(results, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Single(results, r => r.StatusCode == HttpStatusCode.Conflict);
        Assert.Equal(2m, await BalanceAsync(s, s.Cairo));
    }

    [Fact]
    public async Task Two_takes_of_1_from_5_at_the_same_moment_both_succeed()
    {
        var s = await SetUpAsync(cairo: 5);

        var results = await Task.WhenAll(Issue(s, s.Cairo, 1), Issue(s, s.Cairo, 1));

        Assert.All(results, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.Equal(3m, await BalanceAsync(s, s.Cairo));
    }

    [Fact]
    public async Task After_a_burst_of_mixed_operations_each_balance_equals_the_sum_of_its_movements()
    {
        var s = await SetUpAsync(cairo: 10, giza: 10);
        var rng = new Random(20261217);
        var calls = Enumerable.Range(0, 60).Select(n => (n % 4, rng.Next(1, 6), rng.Next(2) == 0)).Select(op => op switch
        {
            (0, var q, var c) => s.Owner.PostJsonAsync("/api/v1/stock/receipts", new { warehouseId = c ? s.Cairo : s.Giza, itemId = s.Item, quantity = q }),
            (1, var q, var c) => Issue(s, c ? s.Cairo : s.Giza, q),
            _ => s.Owner.PostJsonAsync("/api/v1/stock/transfers", new
            {
                fromWarehouseId = op.Item3 ? s.Cairo : s.Giza,
                toWarehouseId = op.Item3 ? s.Giza : s.Cairo,
                itemId = s.Item,
                quantity = op.Item2,
            }),
        });

        var results = await Task.WhenAll(calls);

        Assert.All(results, r => Assert.Contains(r.StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.Conflict }));
        await using var sql = new SqlConnection(factory.ConnectionString);
        await sql.OpenAsync(Ct);
        await using var command = new SqlCommand("""
            SELECT COUNT(*) FROM StockBalances b
            WHERE b.ItemId = @item AND (b.Quantity < 0 OR b.Quantity <>
                (SELECT SUM(m.Quantity) FROM StockMovements m WHERE m.WarehouseId = b.WarehouseId AND m.ItemId = b.ItemId))
            """, sql);
        command.Parameters.AddWithValue("@item", s.Item);
        Assert.Equal(0, (int)(await command.ExecuteScalarAsync(Ct))!);
    }

    [Fact]
    public async Task Transfer_moves_stock_and_a_short_transfer_changes_neither_side()
    {
        var s = await SetUpAsync(cairo: 8);

        var ok = await s.Owner.PostJsonAsync("/api/v1/stock/transfers", new { fromWarehouseId = s.Cairo, toWarehouseId = s.Giza, itemId = s.Item, quantity = 3m });
        var tooMuch = await s.Owner.PostJsonAsync("/api/v1/stock/transfers", new { fromWarehouseId = s.Cairo, toWarehouseId = s.Giza, itemId = s.Item, quantity = 6m });

        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, tooMuch.StatusCode);
        Assert.Equal(5m, await BalanceAsync(s, s.Cairo));
        Assert.Equal(3m, await BalanceAsync(s, s.Giza));
    }

    [Fact]
    public async Task Adjustment_records_the_difference_and_refuses_an_old_count()
    {
        var s = await SetUpAsync(cairo: 10);

        var counted = await s.Owner.PostJsonAsync("/api/v1/stock/adjustments", new { warehouseId = s.Cairo, itemId = s.Item, countedQuantity = 7m, seenQuantity = 10m, reason = "Count 17 Dec" });
        var stale = await s.Owner.PostJsonAsync("/api/v1/stock/adjustments", new { warehouseId = s.Cairo, itemId = s.Item, countedQuantity = 9m, seenQuantity = 10m, reason = "Old sheet" });

        Assert.Equal(HttpStatusCode.OK, counted.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal(7m, await BalanceAsync(s, s.Cairo));
        var latest = (await (await s.Owner.GetPathAsync("/api/v1/stock/movements")).ReadAsync<PagedResult<MovementRow>>()).Items[0];
        Assert.Equal(-3m, latest.Quantity);
    }

    [Fact]
    public async Task Counting_an_item_never_received_creates_its_balance()
    {
        var s = await SetUpAsync();

        var response = await s.Owner.PostJsonAsync("/api/v1/stock/adjustments", new { warehouseId = s.Giza, itemId = s.Item, countedQuantity = 4m, seenQuantity = 0m, reason = "Found in back room" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(4m, await BalanceAsync(s, s.Giza));
    }

    [Fact]
    public async Task Another_companys_item_or_warehouse_is_404()
    {
        var s = await SetUpAsync();
        var other = await SetUpAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await s.Owner.PostJsonAsync("/api/v1/stock/receipts", new { warehouseId = s.Cairo, itemId = other.Item, quantity = 1m })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Owner.PostJsonAsync("/api/v1/stock/receipts", new { warehouseId = other.Cairo, itemId = s.Item, quantity = 1m })).StatusCode);
    }

    [Fact]
    public async Task Accountant_reads_stock_but_cannot_move_it_and_storekeeper_can()
    {
        var s = await SetUpAsync();
        using var accountant = await s.Company.AddUserAsync(Role.Accountant);
        using var storekeeper = await s.Company.AddUserAsync(Role.Storekeeper);
        var receipt = new { warehouseId = s.Cairo, itemId = s.Item, quantity = 1m };

        Assert.Equal(HttpStatusCode.OK, (await accountant.GetPathAsync("/api/v1/stock")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await accountant.PostJsonAsync("/api/v1/stock/receipts", receipt)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await storekeeper.PostJsonAsync("/api/v1/stock/receipts", receipt)).StatusCode);
    }

    [Fact]
    public async Task Stock_list_counts_low_and_out_rows()
    {
        var s = await SetUpAsync(cairo: 3, giza: 50);
        await Issue(s, s.Cairo, 3);

        var page = await (await s.Owner.GetPathAsync("/api/v1/stock?status=Out")).ReadAsync<StockPage>();

        Assert.Equal(new StockCounts(2, 0, 1), page.Counts);
        Assert.Equal(s.Cairo, Assert.Single(page.Rows.Items).WarehouseId);
    }

    [Fact]
    public async Task Database_refuses_a_negative_balance_written_directly()
    {
        var s = await SetUpAsync(cairo: 1);
        await using var sql = new SqlConnection(factory.ConnectionString);
        await sql.OpenAsync(Ct);
        await using var command = new SqlCommand("UPDATE StockBalances SET Quantity = -1 WHERE ItemId = @item", sql);
        command.Parameters.AddWithValue("@item", s.Item);

        var error = await Assert.ThrowsAsync<SqlException>(() => command.ExecuteNonQueryAsync(Ct));

        Assert.Contains("CK_StockBalances_Quantity", error.Message, StringComparison.Ordinal);
    }

    private static Task<HttpResponseMessage> Issue(Setup s, Guid warehouse, decimal quantity) =>
        s.Owner.PostJsonAsync("/api/v1/stock/issues", new { warehouseId = warehouse, itemId = s.Item, quantity });

    private static async Task<decimal> BalanceAsync(Setup s, Guid warehouse)
    {
        var page = await (await s.Owner.GetPathAsync($"/api/v1/stock?warehouseId={warehouse}")).ReadAsync<StockPage>();
        return page.Rows.Items.SingleOrDefault(r => r.ItemId == s.Item)?.Quantity ?? 0m;
    }

    private async Task<Setup> SetUpAsync(decimal cairo = 0, decimal giza = 0)
    {
        var company = await TestCompany.CreateAsync(factory);
        var owner = company.Owner;
        var cairoId = (await (await owner.PostJsonAsync("/api/v1/warehouses", new { code = "CAI", name = "القاهرة" })).ReadAsync<WarehouseDto>()).Id;
        var gizaId = (await (await owner.PostJsonAsync("/api/v1/warehouses", new { code = "GIZ", name = "الجيزة" })).ReadAsync<WarehouseDto>()).Id;
        var item = (await (await owner.PostJsonAsync("/api/v1/items", new { sku = "FLT-014", nameAr = "فلتر هواء", unit = "Piece", salePrice = 120m, reorderLevel = 4m })).ReadAsync<ItemDto>()).Id;
        var setup = new Setup(company, owner, cairoId, gizaId, item);
        foreach (var (warehouse, quantity) in new[] { (cairoId, cairo), (gizaId, giza) }.Where(x => x.Item2 > 0))
        {
            (await owner.PostJsonAsync("/api/v1/stock/receipts", new { warehouseId = warehouse, itemId = item, quantity })).EnsureSuccessStatusCode();
        }

        return setup;
    }

    private sealed record Setup(TestCompany Company, HttpClient Owner, Guid Cairo, Guid Giza, Guid Item);
}

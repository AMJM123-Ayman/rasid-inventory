using System.Net;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Rasid.Application.Dashboard;
using Rasid.Application.Invoices;
using Rasid.Application.Items;
using Rasid.Application.Warehouses;
using Rasid.Domain.Tenancy;
using Rasid.Infrastructure.Reports;
using Rasid.IntegrationTests.Infrastructure;
using Xunit;

namespace Rasid.IntegrationTests.Dashboard;

[Collection(ApiCollection.Name)]
public sealed class DashboardTests(RasidApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Today_starts_at_the_companys_midnight_not_utc()
    {
        var s = await SetUpAsync();
        var lateYesterday = await SellAsync(s, 1, 100m);
        var earlyToday = await SellAsync(s, 1, 40m);
        // Both moments fall on the same UTC date; only Cairo's calendar puts them on different days.
        var todayStart = LocalCalendar.StartUtc(LocalCalendar.Today(DateTimeOffset.UtcNow, "Africa/Cairo"), "Africa/Cairo");
        await SetIssuedAtAsync(lateYesterday, todayStart.AddMinutes(-30));
        await SetIssuedAtAsync(earlyToday, todayStart.AddSeconds(1));

        var view = await DashboardAsync(s.Owner);

        Assert.Equal(40m, view.Sales!.Today);
        Assert.Equal(1, view.Sales.TodayInvoices);
        Assert.Equal(100m, view.Sales.LastDays[^2].Total);
        Assert.Equal(DashboardService.ChartDays, view.Sales.LastDays.Count);
    }

    [Fact]
    public async Task Cancelled_invoices_are_not_sales_and_top_items_rank_by_quantity()
    {
        var s = await SetUpAsync();
        await SellAsync(s, 2, 950m);
        await SellAsync(s, 5, 180m, filter: true);
        var cancelled = await SellAsync(s, 9, 950m);
        (await s.Owner.PostJsonAsync($"/api/v1/invoices/{cancelled}/cancel", new { reason = "test" })).EnsureSuccessStatusCode();

        var sales = (await DashboardAsync(s.Owner)).Sales!;

        Assert.Equal(2 * 950m + 5 * 180m, sales.Today);
        Assert.Equal(2, sales.TodayInvoices);
        Assert.Equal(sales.Today, sales.Month);
        Assert.Equal(["FLT-014", "OIL-5W30"], sales.TopItems.Select(t => t.Sku));
        Assert.Equal(5m, sales.TopItems[0].Quantity);
    }

    [Fact]
    public async Task Storekeeper_gets_low_stock_without_sales_and_companies_stay_apart()
    {
        var s = await SetUpAsync();
        var other = await SetUpAsync();
        await SellAsync(other, 3, 500m);
        await SellAsync(s, 18, 950m);
        using var storekeeper = await s.Company.AddUserAsync(Role.Storekeeper);

        var mine = await DashboardAsync(s.Owner);
        var forStorekeeper = await DashboardAsync(storekeeper);

        Assert.Equal(18 * 950m, mine.Sales!.Today);
        Assert.Null(forStorekeeper.Sales);
        var low = Assert.Single(forStorekeeper.LowStock.Rows);
        Assert.Equal("OIL-5W30", low.Sku);
        Assert.Equal(2m, low.Quantity);
        Assert.Equal(1, forStorekeeper.LowStock.Total);
    }

    [Fact]
    public async Task Summary_job_writes_each_finished_day_once_and_keeps_the_days_figures()
    {
        var s = await SetUpAsync();
        var invoice = await SellAsync(s, 1, 300m);
        var threeDaysAgo = DateTimeOffset.UtcNow.AddDays(-3);
        await SqlAsync("UPDATE StockMovements SET CreatedAtUtc = @at WHERE TenantId = @tenant", s.Company.TenantId, threeDaysAgo);
        await SetIssuedAtAsync(invoice, threeDaysAgo);
        var worker = factory.Services.GetRequiredService<DailySummaryWorker>();

        await worker.RunOnceAsync(Ct);
        var rowsAfterFirst = await SummaryRowsAsync(s.Company.TenantId);
        await worker.RunOnceAsync(Ct);
        (await s.Owner.PostJsonAsync($"/api/v1/invoices/{invoice}/cancel", new { reason = "late return" })).EnsureSuccessStatusCode();

        Assert.InRange(rowsAfterFirst, 3, 4);
        Assert.Equal(rowsAfterFirst, await SummaryRowsAsync(s.Company.TenantId));
        var day = LocalCalendar.Today(threeDaysAgo, "Africa/Cairo");
        // The row was written while the invoice stood, and rows are never rewritten.
        Assert.Equal(300m, (await DashboardAsync(s.Owner)).Sales!.LastDays.Single(d => d.Day == day).Total);
    }

    [Fact]
    public async Task Dashboard_needs_a_signed_in_user()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetPathAsync("/api/v1/dashboard")).StatusCode);
    }

    private static async Task<DashboardView> DashboardAsync(HttpClient client)
    {
        var response = await client.GetPathAsync("/api/v1/dashboard");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.ReadAsync<DashboardView>();
    }

    private static async Task<Guid> SellAsync(Setup s, decimal quantity, decimal price, bool filter = false)
    {
        var draft = await (await s.Owner.PostJsonAsync("/api/v1/invoices", new
        {
            warehouseId = s.Cairo,
            lines = new[] { new { itemId = filter ? s.Filter : s.Oil, quantity, unitPrice = price } },
        })).ReadAsync<InvoiceDto>();
        (await s.Owner.PostJsonAsync($"/api/v1/invoices/{draft.Id}/issue", new { })).EnsureSuccessStatusCode();
        return draft.Id;
    }

    private Task SetIssuedAtAsync(Guid invoice, DateTimeOffset at) =>
        SqlAsync("UPDATE Invoices SET IssuedAtUtc = @at WHERE Id = @tenant", invoice, at);

    private async Task SqlAsync(string sql, Guid id, DateTimeOffset at)
    {
        await using var connection = new SqlConnection(factory.ConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@tenant", id);
        command.Parameters.AddWithValue("@at", at);
        await command.ExecuteNonQueryAsync(Ct);
    }

    private async Task<int> SummaryRowsAsync(Guid tenantId)
    {
        await using var connection = new SqlConnection(factory.ConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new SqlCommand("SELECT COUNT(*) FROM DailySummaries WHERE TenantId = @tenant", connection);
        command.Parameters.AddWithValue("@tenant", tenantId);
        return (int)(await command.ExecuteScalarAsync(Ct))!;
    }

    private async Task<Setup> SetUpAsync()
    {
        var company = await TestCompany.CreateAsync(factory);
        var owner = company.Owner;
        var cairo = (await (await owner.PostJsonAsync("/api/v1/warehouses", new { code = "CAI", name = "القاهرة" })).ReadAsync<WarehouseDto>()).Id;
        var oil = (await (await owner.PostJsonAsync("/api/v1/items", new { sku = "OIL-5W30", nameAr = "زيت محرك", unit = "Piece", salePrice = 950m, reorderLevel = 5m })).ReadAsync<ItemDto>()).Id;
        var filter = (await (await owner.PostJsonAsync("/api/v1/items", new { sku = "FLT-014", nameAr = "فلتر هواء", unit = "Piece", salePrice = 180m, reorderLevel = 2m })).ReadAsync<ItemDto>()).Id;
        foreach (var item in new[] { oil, filter })
        {
            (await owner.PostJsonAsync("/api/v1/stock/receipts", new { warehouseId = cairo, itemId = item, quantity = 20m })).EnsureSuccessStatusCode();
        }

        return new Setup(company, owner, cairo, oil, filter);
    }

    private sealed record Setup(TestCompany Company, HttpClient Owner, Guid Cairo, Guid Oil, Guid Filter);
}

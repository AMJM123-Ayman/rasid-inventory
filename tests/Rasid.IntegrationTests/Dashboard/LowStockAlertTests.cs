using System.Net;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Rasid.Application.Invoices;
using Rasid.Application.Items;
using Rasid.Application.Warehouses;
using Rasid.IntegrationTests.Infrastructure;
using Rasid.IntegrationTests.Screens;
using Xunit;

namespace Rasid.IntegrationTests.Dashboard;

[Collection(ApiCollection.Name)]
public sealed class LowStockAlertTests(RasidApiFactory factory)
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Alert_goes_to_the_company_once_when_a_sale_crosses_the_minimum()
    {
        var mine = await SignUpAsync();
        var other = await SignUpAsync();
        var (cairo, oil, filter) = await StockUpAsync(mine.Api);
        await using var myPage = await ListenAsync(mine.Cookie);
        await using var otherPage = await ListenAsync(other.Cookie);

        await SellAsync(mine.Api, cairo, oil, 16);
        var first = await myPage.NextAsync();
        // 4 left is already under the minimum of 5, so the next sale must not ring again.
        await SellAsync(mine.Api, cairo, oil, 1);
        (await mine.Api.PostJsonAsync("/api/v1/stock/issues", new { warehouseId = cairo, itemId = filter, quantity = 20m })).EnsureSuccessStatusCode();
        var second = await myPage.NextAsync();

        Assert.Equal("OIL-5W30", first.GetProperty("sku").GetString());
        Assert.Equal(4m, first.GetProperty("quantity").GetDecimal());
        Assert.Equal(5m, first.GetProperty("reorderLevel").GetDecimal());
        Assert.Equal("القاهرة", first.GetProperty("warehouseName").GetString());
        Assert.Equal("FLT-014", second.GetProperty("sku").GetString());
        Assert.Equal(0m, second.GetProperty("quantity").GetDecimal());
        Assert.False(otherPage.HasAny, "Another company's page heard this company's alert.");
    }

    [Fact]
    public async Task Alert_hub_refuses_a_visitor_who_is_not_signed_in()
    {
        await using var connection = Connect(cookie: null);

        await Assert.ThrowsAnyAsync<HttpRequestException>(() => connection.StartAsync(Ct));
    }

    private HubConnection Connect(string? cookie) =>
        new HubConnectionBuilder()
            .WithUrl("https://localhost/hubs/alerts", o =>
            {
                o.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler();
                // The test server has no real sockets; long polling goes through the same hub and groups.
                o.Transports = HttpTransportType.LongPolling;
                if (cookie is not null)
                {
                    o.Headers["Cookie"] = cookie;
                }
            })
            .Build();

    private async Task<Page> ListenAsync(string cookie)
    {
        var connection = Connect(cookie);
        var heard = Channel.CreateUnbounded<JsonElement>();
        connection.On<JsonElement[]>("lowStock", alerts =>
        {
            foreach (var a in alerts)
            {
                heard.Writer.TryWrite(a);
            }
        });
        await connection.StartAsync(Ct);
        return new Page(connection, heard.Reader);
    }

    private async Task<(HttpClient Api, string Cookie)> SignUpAsync()
    {
        var browser = Browser.Open(factory);
        var email = Http.NewEmail();
        var response = await browser.SubmitAsync("/ar/sign-up", new()
        {
            ["CompanyName"] = "شركة النور للتجارة",
            ["Country"] = "Egypt",
            ["Email"] = email,
            ["Password"] = TestCompany.Password,
        });
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var cookie = response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("rasid.auth=", StringComparison.Ordinal));

        var api = factory.CreateClient();
        var token = await api.PostJsonAsync("/api/v1/auth/token", new { email, password = TestCompany.Password });
        api.UseToken((await token.ReadAsync<TokenBody>()).AccessToken);
        return (api, cookie[..cookie.IndexOf(';', StringComparison.Ordinal)]);
    }

    private static async Task<(Guid Cairo, Guid Oil, Guid Filter)> StockUpAsync(HttpClient api)
    {
        var cairo = (await (await api.PostJsonAsync("/api/v1/warehouses", new { code = "CAI", name = "القاهرة" })).ReadAsync<WarehouseDto>()).Id;
        var oil = (await (await api.PostJsonAsync("/api/v1/items", new { sku = "OIL-5W30", nameAr = "زيت محرك", unit = "Piece", salePrice = 950m, reorderLevel = 5m })).ReadAsync<ItemDto>()).Id;
        var filter = (await (await api.PostJsonAsync("/api/v1/items", new { sku = "FLT-014", nameAr = "فلتر هواء", unit = "Piece", salePrice = 180m, reorderLevel = 2m })).ReadAsync<ItemDto>()).Id;
        foreach (var item in new[] { oil, filter })
        {
            (await api.PostJsonAsync("/api/v1/stock/receipts", new { warehouseId = cairo, itemId = item, quantity = 20m })).EnsureSuccessStatusCode();
        }

        return (cairo, oil, filter);
    }

    private static async Task SellAsync(HttpClient api, Guid warehouse, Guid item, decimal quantity)
    {
        var draft = await (await api.PostJsonAsync("/api/v1/invoices", new
        {
            warehouseId = warehouse,
            lines = new[] { new { itemId = item, quantity, unitPrice = 950m } },
        })).ReadAsync<InvoiceDto>();
        (await api.PostJsonAsync($"/api/v1/invoices/{draft.Id}/issue", new { })).EnsureSuccessStatusCode();
    }

    private sealed class Page(HubConnection connection, ChannelReader<JsonElement> heard) : IAsyncDisposable
    {
        public bool HasAny => heard.TryPeek(out _);

        public async Task<JsonElement> NextAsync()
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
            timeout.CancelAfter(Wait);
            return await heard.ReadAsync(timeout.Token);
        }

        public ValueTask DisposeAsync() => connection.DisposeAsync();
    }
}

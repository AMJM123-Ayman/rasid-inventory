using System.Net;
using Rasid.Application.Common;
using Rasid.Application.Customers;
using Rasid.Application.Invoices;
using Rasid.Application.Items;
using Rasid.Application.Stock;
using Rasid.Application.Warehouses;
using Rasid.Domain.Invoices;
using Rasid.Domain.Stock;
using Rasid.Domain.Tenancy;
using Rasid.IntegrationTests.Infrastructure;
using Xunit;

namespace Rasid.IntegrationTests.Invoices;

[Collection(ApiCollection.Name)]
public sealed class InvoiceApiTests(RasidApiFactory factory)
{
    [Fact]
    public async Task Draft_is_issued_with_a_number_and_takes_the_stock()
    {
        var s = await SetUpAsync(oil: 10, filter: 5);
        var draft = await DraftAsync(s, (s.Oil, 2m, 950m), (s.Filter, 1m, 180m));

        Assert.Equal(InvoiceStatus.Draft, draft.Status);
        Assert.Null(draft.Number);
        Assert.Equal(2080m, draft.Total);

        var issued = await (await IssueAsync(s, draft.Id)).ReadAsync<InvoiceDto>();

        Assert.Equal(InvoiceStatus.Issued, issued.Status);
        Assert.Matches(@"^INV-\d{4}-0001$", issued.Number);
        Assert.Equal(8m, await BalanceAsync(s, s.Oil));
        Assert.Equal(4m, await BalanceAsync(s, s.Filter));
        var sales = (await (await s.Owner.GetPathAsync("/api/v1/stock/movements")).ReadAsync<PagedResult<MovementRow>>()).Items
            .Where(m => m.Type == MovementType.Sale).ToList();
        Assert.Equal(2, sales.Count);
        Assert.All(sales, m => Assert.Equal(issued.Number, m.Reference));
    }

    [Fact]
    public async Task Vat_is_taken_out_of_each_line()
    {
        var s = await SetUpAsync();

        var draft = await DraftAsync(s, (s.Oil, 1m, 10m), (s.Oil, 1m, 10m), (s.Oil, 1m, 10m));

        Assert.Equal(14m, draft.VatRate);
        Assert.Equal(30m, draft.Total);
        Assert.Equal(3.69m, draft.Vat);
        Assert.Equal(26.31m, draft.Subtotal);
    }

    [Fact]
    public async Task A_short_line_is_named_and_nothing_is_saved()
    {
        var s = await SetUpAsync(oil: 10, filter: 1);
        var draft = await DraftAsync(s, (s.Oil, 3m, 950m), (s.Filter, 2m, 180m));

        var response = await IssueAsync(s, draft.Id);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("Line 2: only 1 available", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
        Assert.Equal(10m, await BalanceAsync(s, s.Oil));
        Assert.Equal(1m, await BalanceAsync(s, s.Filter));
        Assert.Equal(InvoiceStatus.Draft, (await GetAsync(s, draft.Id)).Status);
        Assert.Null((await GetAsync(s, draft.Id)).Number);
    }

    [Fact]
    public async Task Twenty_parallel_issues_get_twenty_numbers_with_no_gaps()
    {
        var s = await SetUpAsync(oil: 100, filter: 100);
        var drafts = new List<InvoiceDto>();
        for (var i = 0; i < 20; i++)
        {
            drafts.Add(await DraftAsync(s, (s.Oil, 2m, 950m), (s.Filter, 1m, 180m)));
        }

        var responses = await Task.WhenAll(drafts.Select(d => IssueAsync(s, d.Id)));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        var numbers = (await Task.WhenAll(responses.Select(r => r.ReadAsync<InvoiceDto>()))).Select(i => int.Parse(i.Number![^4..], System.Globalization.CultureInfo.InvariantCulture)).Order();
        Assert.Equal(Enumerable.Range(1, 20), numbers);
        Assert.Equal(60m, await BalanceAsync(s, s.Oil));
        Assert.Equal(80m, await BalanceAsync(s, s.Filter));
    }

    [Fact]
    public async Task Each_company_counts_its_own_numbers()
    {
        var a = await SetUpAsync(oil: 5);
        var b = await SetUpAsync(oil: 5);

        var first = await (await IssueAsync(a, (await DraftAsync(a, (a.Oil, 1m, 950m))).Id)).ReadAsync<InvoiceDto>();
        var second = await (await IssueAsync(b, (await DraftAsync(b, (b.Oil, 1m, 950m))).Id)).ReadAsync<InvoiceDto>();

        Assert.EndsWith("-0001", first.Number, StringComparison.Ordinal);
        Assert.EndsWith("-0001", second.Number, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_same_draft_issued_twice_at_once_is_issued_once()
    {
        var s = await SetUpAsync(oil: 10);
        var draft = await DraftAsync(s, (s.Oil, 4m, 950m));

        var responses = await Task.WhenAll(IssueAsync(s, draft.Id), IssueAsync(s, draft.Id));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Conflict);
        Assert.Equal(6m, await BalanceAsync(s, s.Oil));
    }

    [Fact]
    public async Task An_issued_invoice_cannot_be_edited_or_deleted()
    {
        var s = await SetUpAsync(oil: 10);
        var draft = await DraftAsync(s, (s.Oil, 1m, 950m));
        var issued = await (await IssueAsync(s, draft.Id)).ReadAsync<InvoiceDto>();

        var edit = await s.Owner.PutJsonAsync($"/api/v1/invoices/{draft.Id}", new
        {
            warehouseId = s.Cairo,
            lines = new[] { new { itemId = s.Oil, quantity = 5m, unitPrice = 1m } },
            version = issued.Version,
        });
        var delete = await s.Owner.DeleteAsync(new Uri($"/api/v1/invoices/{draft.Id}", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Conflict, edit.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, delete.StatusCode);
        Assert.Equal(950m, (await GetAsync(s, draft.Id)).Total);
    }

    [Fact]
    public async Task Cancel_puts_the_stock_back_and_keeps_the_number_used()
    {
        var s = await SetUpAsync(oil: 10);
        var first = await (await IssueAsync(s, (await DraftAsync(s, (s.Oil, 3m, 950m))).Id)).ReadAsync<InvoiceDto>();

        var cancel = await s.Owner.PostJsonAsync($"/api/v1/invoices/{first.Id}/cancel", new { reason = "Customer returned it" });
        var second = await (await IssueAsync(s, (await DraftAsync(s, (s.Oil, 1m, 950m))).Id)).ReadAsync<InvoiceDto>();

        Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
        var cancelled = await GetAsync(s, first.Id);
        Assert.Equal(InvoiceStatus.Cancelled, cancelled.Status);
        Assert.Equal(first.Number, cancelled.Number);
        Assert.EndsWith("-0002", second.Number, StringComparison.Ordinal);
        Assert.Equal(9m, await BalanceAsync(s, s.Oil));
        var reversal = (await (await s.Owner.GetPathAsync("/api/v1/stock/movements")).ReadAsync<PagedResult<MovementRow>>()).Items
            .Single(m => m.Type == MovementType.SaleReversal);
        Assert.Equal(3m, reversal.Quantity);
        Assert.Equal(first.Number, reversal.Reference);
    }

    [Fact]
    public async Task A_draft_cannot_be_cancelled_and_a_cancelled_invoice_not_again()
    {
        var s = await SetUpAsync(oil: 10);
        var draft = await DraftAsync(s, (s.Oil, 1m, 950m));

        Assert.Equal(HttpStatusCode.Conflict, (await s.Owner.PostJsonAsync($"/api/v1/invoices/{draft.Id}/cancel", new { reason = "x" })).StatusCode);
        await IssueAsync(s, draft.Id);
        Assert.Equal(HttpStatusCode.OK, (await s.Owner.PostJsonAsync($"/api/v1/invoices/{draft.Id}/cancel", new { reason = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await s.Owner.PostJsonAsync($"/api/v1/invoices/{draft.Id}/cancel", new { reason = "x" })).StatusCode);
        Assert.Equal(10m, await BalanceAsync(s, s.Oil));
    }

    [Fact]
    public async Task Walk_in_sale_needs_no_customer_and_a_named_customer_is_shown()
    {
        var s = await SetUpAsync();
        var customer = await (await s.Owner.PostJsonAsync("/api/v1/customers", new { name = "ورشة الأمل", phone = "01001234567", taxNumber = "123-456-789" })).ReadAsync<CustomerDto>();

        var walkIn = await DraftAsync(s, (s.Oil, 1m, 950m));
        var named = await (await s.Owner.PostJsonAsync("/api/v1/invoices", new
        {
            customerId = customer.Id,
            warehouseId = s.Cairo,
            lines = new[] { new { itemId = s.Oil, quantity = 1m, unitPrice = 950m } },
        })).ReadAsync<InvoiceDto>();

        Assert.Null(walkIn.CustomerName);
        Assert.Equal("ورشة الأمل", named.CustomerName);
        Assert.Equal("123-456-789", named.CustomerTaxNumber);
        var list = await (await s.Owner.GetPathAsync("/api/v1/invoices?q=الأمل")).ReadAsync<InvoicePage>();
        Assert.Equal(named.Id, Assert.Single(list.Rows.Items).Id);
    }

    [Fact]
    public async Task Another_companys_invoice_customer_or_item_is_not_reachable()
    {
        var s = await SetUpAsync(oil: 5);
        var other = await SetUpAsync(oil: 5);
        var theirs = await DraftAsync(other, (other.Oil, 1m, 950m));
        var theirCustomer = await (await other.Owner.PostJsonAsync("/api/v1/customers", new { name = "Other" })).ReadAsync<CustomerDto>();

        Assert.Equal(HttpStatusCode.NotFound, (await s.Owner.GetPathAsync($"/api/v1/invoices/{theirs.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await IssueAsync(s, theirs.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Owner.GetPathAsync($"/api/v1/customers/{theirCustomer.Id}")).StatusCode);
        var withTheirItem = await s.Owner.PostJsonAsync("/api/v1/invoices", new
        {
            warehouseId = s.Cairo,
            lines = new[] { new { itemId = other.Oil, quantity = 1m, unitPrice = 1m } },
        });
        var withTheirCustomer = await s.Owner.PostJsonAsync("/api/v1/invoices", new
        {
            customerId = theirCustomer.Id,
            warehouseId = s.Cairo,
            lines = new[] { new { itemId = s.Oil, quantity = 1m, unitPrice = 1m } },
        });
        Assert.Equal(HttpStatusCode.BadRequest, withTheirItem.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, withTheirCustomer.StatusCode);
    }

    [Fact]
    public async Task Storekeeper_cannot_see_invoices_or_customers_and_accountant_can_issue()
    {
        var s = await SetUpAsync(oil: 5);
        using var storekeeper = await s.Company.AddUserAsync(Role.Storekeeper);
        using var accountant = await s.Company.AddUserAsync(Role.Accountant);
        var draft = await DraftAsync(s, (s.Oil, 1m, 950m));

        Assert.Equal(HttpStatusCode.Forbidden, (await storekeeper.GetPathAsync("/api/v1/invoices")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await storekeeper.PostJsonAsync($"/api/v1/invoices/{draft.Id}/issue", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await storekeeper.GetPathAsync("/api/v1/customers")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await accountant.PostJsonAsync($"/api/v1/invoices/{draft.Id}/issue", new { })).StatusCode);
    }

    [Fact]
    public async Task Draft_lines_can_be_changed_and_a_draft_deleted()
    {
        var s = await SetUpAsync();
        var draft = await DraftAsync(s, (s.Oil, 1m, 950m));

        var edited = await (await s.Owner.PutJsonAsync($"/api/v1/invoices/{draft.Id}", new
        {
            warehouseId = s.Cairo,
            lines = new[] { new { itemId = s.Filter, quantity = 2m, unitPrice = 175m } },
            version = draft.Version,
        })).ReadAsync<InvoiceDto>();
        var stale = await s.Owner.PutJsonAsync($"/api/v1/invoices/{draft.Id}", new
        {
            warehouseId = s.Cairo,
            lines = new[] { new { itemId = s.Oil, quantity = 1m, unitPrice = 1m } },
            version = draft.Version,
        });

        Assert.Equal(350m, edited.Total);
        Assert.Equal(s.Filter, Assert.Single(edited.Lines).ItemId);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await s.Owner.DeleteAsync(new Uri($"/api/v1/invoices/{draft.Id}", UriKind.Relative), TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Owner.GetPathAsync($"/api/v1/invoices/{draft.Id}")).StatusCode);
    }

    [Fact]
    public async Task After_sales_and_cancels_each_balance_equals_the_sum_of_its_movements()
    {
        var s = await SetUpAsync(oil: 50, filter: 50);
        var ids = new List<Guid>();
        for (var i = 0; i < 8; i++)
        {
            ids.Add((await DraftAsync(s, (s.Oil, i + 1, 950m), (s.Filter, 2m, 180m))).Id);
        }

        await Task.WhenAll(ids.Select(id => IssueAsync(s, id)));
        await Task.WhenAll(ids.Where((_, i) => i % 3 == 0).Select(id => s.Owner.PostJsonAsync($"/api/v1/invoices/{id}/cancel", new { reason = "test" })));

        var movements = (await (await s.Owner.GetPathAsync("/api/v1/stock/movements?pageSize=100")).ReadAsync<PagedResult<MovementRow>>()).Items;
        foreach (var item in new[] { s.Oil, s.Filter })
        {
            Assert.Equal(movements.Where(m => m.ItemId == item).Sum(m => m.Quantity), await BalanceAsync(s, item));
        }
    }

    [Fact]
    public async Task Issued_and_cancelled_invoices_print_and_a_draft_does_not()
    {
        var s = await SetUpAsync(oil: 10, filter: 5);
        var customer = await (await s.Owner.PostJsonAsync("/api/v1/customers", new { name = "Nile Motors (Giza) #2", phone = "+20 100 123 4567", taxNumber = "123-456-789" })).ReadAsync<CustomerDto>();
        var draft = await (await s.Owner.PostJsonAsync("/api/v1/invoices", new
        {
            customerId = customer.Id,
            warehouseId = s.Cairo,
            lines = new[] { new { itemId = s.Oil, quantity = 2.5m, unitPrice = 950m }, new { itemId = s.Filter, quantity = 1m, unitPrice = 180m } },
        })).ReadAsync<InvoiceDto>();

        var draftPdf = await s.Owner.GetPathAsync($"/api/v1/invoices/{draft.Id}/pdf");
        (await IssueAsync(s, draft.Id)).EnsureSuccessStatusCode();
        var issuedPdf = await s.Owner.GetPathAsync($"/api/v1/invoices/{draft.Id}/pdf");
        await s.Owner.PostJsonAsync($"/api/v1/invoices/{draft.Id}/cancel", new { reason = "Wrong customer / مرتجع" });
        var cancelledPdf = await s.Owner.GetPathAsync($"/api/v1/invoices/{draft.Id}/pdf");

        Assert.Equal(HttpStatusCode.NotFound, draftPdf.StatusCode);
        foreach (var pdf in new[] { issuedPdf, cancelledPdf })
        {
            Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
            Assert.Equal("application/pdf", pdf.Content.Headers.ContentType?.MediaType);
            var bytes = await pdf.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
            Assert.Equal("%PDF"u8.ToArray(), bytes[..4]);
        }
    }

    private static Task<HttpResponseMessage> IssueAsync(Setup s, Guid id) =>
        s.Owner.PostJsonAsync($"/api/v1/invoices/{id}/issue", new { });

    private static async Task<InvoiceDto> GetAsync(Setup s, Guid id) =>
        await (await s.Owner.GetPathAsync($"/api/v1/invoices/{id}")).ReadAsync<InvoiceDto>();

    private static async Task<InvoiceDto> DraftAsync(Setup s, params (Guid Item, decimal Quantity, decimal Price)[] lines)
    {
        var response = await s.Owner.PostJsonAsync("/api/v1/invoices", new
        {
            warehouseId = s.Cairo,
            lines = lines.Select(l => new { itemId = l.Item, quantity = l.Quantity, unitPrice = l.Price }),
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.ReadAsync<InvoiceDto>();
    }

    private static async Task<decimal> BalanceAsync(Setup s, Guid item)
    {
        var page = await (await s.Owner.GetPathAsync($"/api/v1/stock?warehouseId={s.Cairo}")).ReadAsync<StockPage>();
        return page.Rows.Items.SingleOrDefault(r => r.ItemId == item)?.Quantity ?? 0m;
    }

    private async Task<Setup> SetUpAsync(decimal oil = 0, decimal filter = 0)
    {
        var company = await TestCompany.CreateAsync(factory);
        var owner = company.Owner;
        var cairo = (await (await owner.PostJsonAsync("/api/v1/warehouses", new { code = "CAI", name = "القاهرة" })).ReadAsync<WarehouseDto>()).Id;
        var oilId = (await (await owner.PostJsonAsync("/api/v1/items", new { sku = "OIL-5W30", nameAr = "زيت محرك", unit = "Piece", salePrice = 950m, reorderLevel = 5m })).ReadAsync<ItemDto>()).Id;
        var filterId = (await (await owner.PostJsonAsync("/api/v1/items", new { sku = "FLT-014", nameAr = "فلتر هواء", unit = "Piece", salePrice = 180m, reorderLevel = 2m })).ReadAsync<ItemDto>()).Id;
        foreach (var (item, quantity) in new[] { (oilId, oil), (filterId, filter) }.Where(x => x.Item2 > 0))
        {
            (await owner.PostJsonAsync("/api/v1/stock/receipts", new { warehouseId = cairo, itemId = item, quantity })).EnsureSuccessStatusCode();
        }

        return new Setup(company, owner, cairo, oilId, filterId);
    }

    private sealed record Setup(TestCompany Company, HttpClient Owner, Guid Cairo, Guid Oil, Guid Filter);
}

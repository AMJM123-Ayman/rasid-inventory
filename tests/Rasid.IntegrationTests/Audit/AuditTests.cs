using System.Net;
using System.Text.Json;
using Rasid.Application.Common;
using Rasid.Application.Invoices;
using Rasid.Application.Items;
using Rasid.Application.Warehouses;
using Rasid.Domain.Tenancy;
using Rasid.IntegrationTests.Infrastructure;
using Rasid.IntegrationTests.Screens;
using Xunit;

namespace Rasid.IntegrationTests.Audit;

[Collection(ApiCollection.Name)]
public sealed class AuditTests(RasidApiFactory factory)
{
    [Fact]
    public async Task A_price_change_keeps_the_old_and_new_price_and_who_made_it()
    {
        var company = await TestCompany.CreateAsync(factory);
        var item = await CreateItemAsync(company.Owner);

        var updated = await company.Owner.PutJsonAsync($"/api/v1/items/{item.Id}", new
        {
            sku = item.Sku,
            nameAr = item.NameAr,
            unit = "Piece",
            salePrice = 990m,
            reorderLevel = 5m,
            version = item.Version,
        });
        updated.EnsureSuccessStatusCode();

        var log = await LogAsync(company.Owner, "Item");
        Assert.Equal(["Updated", "Created"], log.Items.Select(e => e.Action));
        var change = Assert.Single(log.Items[0].Changes);
        Assert.Equal("SalePrice", change.Key);
        Assert.Equal(950m, change.Value.Old!.Value.GetDecimal());
        Assert.Equal(990m, change.Value.New!.Value.GetDecimal());
        Assert.Equal("OIL-5W30", log.Items[0].Label);
        Assert.NotNull(log.Items[0].UserEmail);
        Assert.DoesNotContain("Version", log.Items[1].Changes.Keys);
        Assert.Equal("زيت محرك", log.Items[1].Changes["NameAr"].New!.Value.GetString());
    }

    [Fact]
    public async Task An_invoice_shows_created_issued_and_cancelled_with_the_reason()
    {
        var company = await TestCompany.CreateAsync(factory);
        var item = await CreateItemAsync(company.Owner);
        var warehouse = (await (await company.Owner.PostJsonAsync("/api/v1/warehouses", new { code = "CAI", name = "القاهرة" })).ReadAsync<WarehouseDto>()).Id;
        (await company.Owner.PostJsonAsync("/api/v1/stock/receipts", new { warehouseId = warehouse, itemId = item.Id, quantity = 10m })).EnsureSuccessStatusCode();
        var draft = await (await company.Owner.PostJsonAsync("/api/v1/invoices", new
        {
            warehouseId = warehouse,
            lines = new[] { new { itemId = item.Id, quantity = 2m, unitPrice = 950m } },
        })).ReadAsync<InvoiceDto>();

        (await company.Owner.PostJsonAsync($"/api/v1/invoices/{draft.Id}/issue", new { })).EnsureSuccessStatusCode();
        (await company.Owner.PostJsonAsync($"/api/v1/invoices/{draft.Id}/cancel", new { reason = "Customer returned it" })).EnsureSuccessStatusCode();

        var log = await LogAsync(company.Owner, "Invoice");
        Assert.Equal(["Cancelled", "Issued", "Created"], log.Items.Select(e => e.Action));
        Assert.All(log.Items, e => Assert.Equal(draft.Id.ToString(), e.EntityId));
        Assert.Equal("Customer returned it", log.Items[0].Changes["CancelReason"].New!.Value.GetString());
        Assert.Equal("Issued", log.Items[1].Changes["Status"].New!.Value.GetString());
        Assert.StartsWith("INV-", log.Items[0].Label, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Joining_by_invitation_is_recorded_as_the_new_user()
    {
        var company = await TestCompany.CreateAsync(factory);
        using var storekeeper = await company.AddUserAsync(Role.Storekeeper);

        var joined = Assert.Single((await LogAsync(company.Owner, "Member")).Items);
        var invitation = await LogAsync(company.Owner, "Invitation");

        Assert.Equal("Joined", joined.Action);
        Assert.Equal("Storekeeper", joined.Changes["Role"].New!.Value.GetString());
        Assert.Equal(joined.EntityId, joined.UserId.ToString());
        Assert.Equal(["Accepted", "Created"], invitation.Items.Select(e => e.Action));
        Assert.Equal(joined.UserEmail, invitation.Items[0].UserEmail);
        Assert.DoesNotContain(invitation.Items, e => e.Changes.ContainsKey("TokenHash"));
    }

    [Fact]
    public async Task Only_the_owner_reads_the_log_and_only_their_own_company()
    {
        var company = await TestCompany.CreateAsync(factory);
        await CreateItemAsync(company.Owner);
        var other = await TestCompany.CreateAsync(factory);
        using var storekeeper = await company.AddUserAsync(Role.Storekeeper);
        using var accountant = await company.AddUserAsync(Role.Accountant);

        Assert.Equal(HttpStatusCode.Forbidden, (await storekeeper.GetPathAsync("/api/v1/audit")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await accountant.GetPathAsync("/api/v1/audit")).StatusCode);
        Assert.Equal(0, (await LogAsync(other.Owner, null)).Total);
    }

    [Fact]
    public async Task A_refused_save_leaves_no_entry()
    {
        var company = await TestCompany.CreateAsync(factory);
        await CreateItemAsync(company.Owner);

        var duplicate = await company.Owner.PostJsonAsync("/api/v1/items", new { sku = "OIL-5W30", nameAr = "نسخة", unit = "Piece", salePrice = 1m, reorderLevel = 0m });

        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal(1, (await LogAsync(company.Owner, "Item")).Total);
    }

    [Fact]
    public async Task Owner_screen_lists_what_was_added()
    {
        var (owner, _) = await Browser.SignUpAsync(factory);
        await owner.CreateWarehouseAsync("alx", "الإسكندرية");

        var html = await owner.HtmlAsync("/ar/audit?entity=Warehouse");

        Assert.Contains("سجل العمليات", html, StringComparison.Ordinal);
        Assert.Contains("إضافة", html, StringComparison.Ordinal);
        Assert.Contains("<bdi class=\"audit-label\">ALX</bdi>", html, StringComparison.Ordinal);
        Assert.Contains("الإسكندرية", html, StringComparison.Ordinal);
    }

    private static async Task<ItemDto> CreateItemAsync(HttpClient owner) =>
        await (await owner.PostJsonAsync("/api/v1/items", new { sku = "OIL-5W30", nameAr = "زيت محرك", unit = "Piece", salePrice = 950m, reorderLevel = 5m }))
            .ReadAsync<ItemDto>();

    private static async Task<PagedResult<Entry>> LogAsync(HttpClient owner, string? entity)
    {
        var response = await owner.GetPathAsync(entity is null ? "/api/v1/audit" : $"/api/v1/audit?entity={entity}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.ReadAsync<PagedResult<Entry>>();
    }

    private sealed record Change(JsonElement? Old, JsonElement? New);

    private sealed record Entry(
        Guid Id, DateTimeOffset AtUtc, Guid? UserId, string? UserEmail, string Entity, string EntityId, string? Label, string Action,
        Dictionary<string, Change> Changes);
}

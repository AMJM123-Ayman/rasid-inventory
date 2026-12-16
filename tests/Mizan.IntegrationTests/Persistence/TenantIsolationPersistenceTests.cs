using Microsoft.EntityFrameworkCore;
using Mizan.Domain.Tenancy;
using Mizan.Domain.Warehouses;
using Mizan.Infrastructure.Persistence;
using Mizan.Infrastructure.Tenancy;
using Mizan.IntegrationTests.Infrastructure;
using Xunit;

namespace Mizan.IntegrationTests.Persistence;

[Collection(ApiCollection.Name)]
public sealed class TenantIsolationPersistenceTests(MizanApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Reads_never_return_another_companys_rows()
    {
        var (a, b) = (await NewCompanyAsync(), await NewCompanyAsync());
        await AddWarehouseAsync(a, "A-ONLY");
        await AddWarehouseAsync(b, "B-ONLY");

        await using var db = Context(a);
        var codes = await db.Warehouses.Select(w => w.Code).ToListAsync(Ct);

        Assert.Equal(["A-ONLY"], codes);
    }

    [Fact]
    public async Task Reads_without_tenant_context_return_nothing()
    {
        await AddWarehouseAsync(await NewCompanyAsync(), "ANY");

        await using var db = Context(TestTenant.None);

        Assert.Empty(await db.Warehouses.ToListAsync(Ct));
    }

    [Fact]
    public async Task Adding_a_row_without_tenant_context_throws()
    {
        await using var db = Context(TestTenant.None);
        db.Warehouses.Add(Warehouse.Create("NO-TENANT", "Nowhere"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync(Ct));
    }

    [Fact]
    public async Task Adding_a_row_for_another_company_throws()
    {
        var (a, b) = (await NewCompanyAsync(), await NewCompanyAsync());
        await using var db = Context(a);
        var warehouse = Warehouse.Create("SNEAKY", "Sneaky");
        db.Warehouses.Add(warehouse);
        db.Entry(warehouse).Property(w => w.TenantId).CurrentValue = b.TenantId;

        await Assert.ThrowsAsync<TenantIdChangedException>(() => db.SaveChangesAsync(Ct));
    }

    [Fact]
    public async Task Changing_another_companys_row_throws()
    {
        var (a, b) = (await NewCompanyAsync(), await NewCompanyAsync());
        var id = await AddWarehouseAsync(b, "B-ROW");

        await using var db = Context(a);
        var stranger = await db.Warehouses.IgnoreQueryFilters().SingleAsync(w => w.Id == id, Ct);
        stranger.Update("B-ROW", "Taken over", isActive: false);

        await Assert.ThrowsAsync<TenantIdChangedException>(() => db.SaveChangesAsync(Ct));
    }

    [Fact]
    public async Task Moving_a_row_to_another_company_throws()
    {
        var (a, b) = (await NewCompanyAsync(), await NewCompanyAsync());
        var id = await AddWarehouseAsync(a, "MINE");

        await using var db = Context(a);
        var mine = await db.Warehouses.SingleAsync(w => w.Id == id, Ct);
        db.Entry(mine).Property(w => w.TenantId).CurrentValue = b.TenantId;

        await Assert.ThrowsAsync<TenantIdChangedException>(() => db.SaveChangesAsync(Ct));
    }

    [Fact]
    public async Task Deleting_another_companys_row_throws()
    {
        var (a, b) = (await NewCompanyAsync(), await NewCompanyAsync());
        var id = await AddWarehouseAsync(b, "B-DEL");

        await using var db = Context(a);
        db.Warehouses.Remove(await db.Warehouses.IgnoreQueryFilters().SingleAsync(w => w.Id == id, Ct));

        await Assert.ThrowsAsync<TenantIdChangedException>(() => db.SaveChangesAsync(Ct));
    }

    [Fact]
    public async Task Added_row_gets_current_tenant_when_empty()
    {
        var a = await NewCompanyAsync();
        var id = await AddWarehouseAsync(a, "FILLED");

        await using var db = Context(TestTenant.None);
        var saved = await db.Warehouses.IgnoreQueryFilters().SingleAsync(w => w.Id == id, Ct);

        Assert.Equal(a.TenantId, saved.TenantId);
    }

    private MizanDbContext Context(TestTenant tenant) =>
        new(new DbContextOptionsBuilder<MizanDbContext>()
            .UseSqlServer(factory.ConnectionString)
            .AddInterceptors(new TenantIsolationInterceptor(tenant))
            .Options, tenant);

    private async Task<TestTenant> NewCompanyAsync()
    {
        var tenant = Tenant.Create("Test company", Country.Egypt, "en");
        await using var db = Context(TestTenant.None);
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync(Ct);
        return TestTenant.For(tenant.Id);
    }

    private async Task<Guid> AddWarehouseAsync(TestTenant tenant, string code)
    {
        await using var db = Context(tenant);
        var warehouse = Warehouse.Create(code, "Warehouse " + code);
        db.Warehouses.Add(warehouse);
        await db.SaveChangesAsync(Ct);
        return warehouse.Id;
    }
}

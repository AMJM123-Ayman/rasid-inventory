using System.Net;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Rasid.Domain.Invoices;
using Rasid.Domain.Tenancy;
using Rasid.Infrastructure.Demo;
using Rasid.Infrastructure.Persistence;
using Rasid.IntegrationTests.Infrastructure;
using Rasid.IntegrationTests.Screens;
using Xunit;

namespace Rasid.IntegrationTests.Demo;

[Collection(ApiCollection.Name)]
public sealed class DemoTests(RasidApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private WebApplicationFactory<Program> DemoOn() => factory.WithWebHostBuilder(b => b.UseSetting("Demo:Enabled", "true"));

    [Fact]
    public async Task The_button_signs_in_as_the_sample_owner_and_every_page_says_it_is_sample_data()
    {
        await using var site = DemoOn();
        var visitor = Browser.Open(site);

        var signIn = await visitor.HtmlAsync("/ar/sign-in");
        var clicked = await visitor.SubmitAsync("/ar/sign-in", [], "/ar/demo");
        var dashboard = await visitor.HtmlAsync("/ar/dashboard");

        Assert.Contains("action=\"/ar/demo\"", signIn, StringComparison.Ordinal);
        Assert.Equal("/ar/dashboard", clicked.Headers.Location?.OriginalString);
        Assert.Contains("class=\"demo-ribbon\"", dashboard, StringComparison.Ordinal);
        Assert.Contains("(بيانات تجريبية)", dashboard, StringComparison.Ordinal);
        Assert.Contains("تيل فرامل أمامي", dashboard, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_the_setting_there_is_no_button_and_no_demo()
    {
        var visitor = Browser.Open(factory);

        var signIn = await visitor.HtmlAsync("/ar/sign-in");
        var clicked = await visitor.SubmitAsync("/ar/sign-in", [], "/ar/demo");

        Assert.DoesNotContain("/ar/demo", signIn, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, clicked.StatusCode);
    }

    [Fact]
    public async Task Clicks_on_the_same_day_share_one_company_even_at_the_same_moment()
    {
        await using var site = DemoOn();
        await ClickAsync(site);
        var before = await DemoTenantIdAsync();

        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => ClickAsync(site)));

        Assert.Equal(before, await DemoTenantIdAsync());
    }

    [Fact]
    public async Task A_company_filled_on_an_earlier_day_is_replaced_and_its_visitors_signed_out()
    {
        await using var site = DemoOn();
        var yesterdaysVisitor = await ClickAsync(site);
        var old = await DemoTenantIdAsync();
        await WithDbAsync(db => db.Database.ExecuteSqlAsync($"UPDATE Tenants SET DemoSeededOn = DATEADD(day, -1, DemoSeededOn) WHERE Id = {old}", Ct));

        await ClickAsync(site);
        var fresh = await DemoTenantIdAsync();
        var oldRows = await WithDbAsync(db => db.Invoices.IgnoreQueryFilters().CountAsync(i => i.TenantId == old, Ct));
        var stale = await yesterdaysVisitor.GetPathAsync("/ar/dashboard");

        Assert.NotEqual(old, fresh);
        Assert.Equal(0, oldRows);
        Assert.StartsWith("/ar/sign-in", stale.Headers.Location?.OriginalString, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_sample_data_hangs_together()
    {
        await using var site = DemoOn();
        await ClickAsync(site);
        var tenant = await DemoTenantIdAsync();

        await WithDbAsync(async db =>
        {
            var issued = await db.Invoices.IgnoreQueryFilters()
                .Where(i => i.TenantId == tenant && i.Number != null)
                .OrderBy(i => i.IssuedAtUtc)
                .Select(i => new { i.Number, i.Status, i.IssuedAtUtc })
                .ToListAsync(Ct);
            var balances = await db.StockBalances.IgnoreQueryFilters().Where(b => b.TenantId == tenant).ToListAsync(Ct);
            var movements = await db.StockMovements.IgnoreQueryFilters().Where(m => m.TenantId == tenant)
                .GroupBy(m => new { m.WarehouseId, m.ItemId })
                .Select(g => new { g.Key.WarehouseId, g.Key.ItemId, Sum = g.Sum(m => m.Quantity) })
                .ToListAsync(Ct);
            var summaries = await db.DailySummaries.IgnoreQueryFilters().Where(s => s.TenantId == tenant).ToListAsync(Ct);
            var drafts = await db.Invoices.IgnoreQueryFilters().CountAsync(i => i.TenantId == tenant && i.Status == InvoiceStatus.Draft, Ct);

            Assert.True(issued.Count >= 15);
            // Numbers follow the issue time, per year, without gaps.
            foreach (var year in issued.GroupBy(i => i.Number![4..8]))
            {
                Assert.Equal(Enumerable.Range(1, year.Count()).Select(n => $"INV-{year.Key}-{n:0000}"), year.Select(i => i.Number));
            }

            Assert.Single(issued, i => i.Status == InvoiceStatus.Cancelled);
            Assert.Equal(1, drafts);
            Assert.All(balances, b => Assert.Equal(movements.Single(m => m.WarehouseId == b.WarehouseId && m.ItemId == b.ItemId).Sum, b.Quantity));
            Assert.Contains(summaries, s => s.SalesTotal > 0);
            Assert.True((issued[^1].IssuedAtUtc!.Value - issued[0].IssuedAtUtc!.Value).TotalDays >= 7);
        });
    }

    [Fact]
    public async Task The_sample_owner_has_no_password_way_in_and_the_address_cannot_be_taken()
    {
        await using var site = DemoOn();
        await ClickAsync(site);

        var token = await site.CreateClient().PostJsonAsync("/api/v1/auth/token", new { email = DemoCompany.Email, password = TestCompany.Password });
        var signUp = await site.CreateClient().PostJsonAsync("/api/v1/auth/signup", new
        {
            companyName = "شركة",
            country = "Egypt",
            email = "someone@" + DemoCompany.EmailDomain,
            password = TestCompany.Password,
            language = "ar",
        });

        Assert.Equal(HttpStatusCode.Unauthorized, token.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, signUp.StatusCode);
    }

    [Fact]
    public async Task Team_and_settings_changes_are_refused_in_the_sample_company_only()
    {
        await using var site = DemoOn();
        var visitor = await ClickAsync(site);
        var tenant = await DemoTenantIdAsync();

        var invite = await visitor.SubmitAsync("/ar/users", new() { ["Email"] = Http.NewEmail(), ["Role"] = "Storekeeper" }, "/ar/users/invite");
        var settingsPage = await visitor.HtmlAsync("/ar/settings");
        var rename = await visitor.SubmitAsync("/ar/settings", new() { ["Name"] = "اسم آخر", ["VatRate"] = "14", ["DefaultLanguage"] = "ar" });
        var afterwards = await visitor.HtmlAsync("/ar/users");

        Assert.Equal("/ar/users", invite.Headers.Location?.OriginalString);
        Assert.Equal("/ar/settings", rename.Headers.Location?.OriginalString);
        Assert.Contains("<fieldset class=\"plain\" disabled", settingsPage, StringComparison.Ordinal);
        Assert.Contains("مقفولة في الشركة التجريبية", afterwards, StringComparison.Ordinal);
        Assert.Equal(0, await WithDbAsync(db => db.Invitations.IgnoreQueryFilters().CountAsync(i => i.TenantId == tenant, Ct)));
        Assert.Contains("(بيانات تجريبية)", await WithDbAsync(db => db.Tenants.Where(t => t.Id == tenant).Select(t => t.Name).SingleAsync(Ct)), StringComparison.Ordinal);

        var (owner, _) = await Browser.SignUpAsync(site);
        var normal = await owner.SubmitAsync("/ar/users", new() { ["Email"] = Http.NewEmail(), ["Role"] = "Storekeeper" }, "/ar/users/invite");
        Assert.Contains("id=\"invite-link\"", await owner.HtmlAsync("/ar/users"), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Redirect, normal.StatusCode);
    }

    [Fact]
    public async Task Keys_kept_in_the_database_are_shared_by_a_second_app_instance()
    {
        await using var first = factory.WithWebHostBuilder(b => b.UseSetting("DataProtection:InDatabase", "true"));
        await using var second = factory.WithWebHostBuilder(b => b.UseSetting("DataProtection:InDatabase", "true"));

        var secret = first.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector("test").Protect("رصيد");
        var read = second.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector("test").Unprotect(secret);

        Assert.Equal("رصيد", read);
    }

    [Fact]
    public async Task Behind_the_proxy_a_forwarded_https_request_gets_a_secure_cookie()
    {
        await using var site = factory.WithWebHostBuilder(b => b.UseSetting("ForwardedHeaders:Enabled", "true"));
        var client = site.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("http://localhost"), AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("X-Forwarded-Proto", "https");

        var page = await client.GetPathAsync("/ar/sign-in");

        Assert.Contains(page.Headers.GetValues("Set-Cookie"), c => c.Contains("secure", StringComparison.OrdinalIgnoreCase));
    }

    private static async Task<HttpClient> ClickAsync(WebApplicationFactory<Program> site)
    {
        var visitor = Browser.Open(site);
        var clicked = await visitor.SubmitAsync("/ar/sign-in", [], "/ar/demo");
        Assert.Equal(HttpStatusCode.Redirect, clicked.StatusCode);
        return visitor;
    }

    private Task<Guid> DemoTenantIdAsync() => WithDbAsync(db => db.Tenants.Where(t => t.IsDemo).Select(t => t.Id).SingleAsync(Ct));

    private async Task<T> WithDbAsync<T>(Func<RasidDbContext, Task<T>> work)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<RasidDbContext>());
    }

    private async Task WithDbAsync(Func<RasidDbContext, Task> work)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await work(scope.ServiceProvider.GetRequiredService<RasidDbContext>());
    }
}

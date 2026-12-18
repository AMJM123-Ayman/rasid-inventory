using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Rasid.Application.Abstractions;
using Rasid.Application.Common;
using Rasid.Application.Customers;
using Rasid.Application.Dashboard;
using Rasid.Application.Invoices;
using Rasid.Application.Items;
using Rasid.Application.Warehouses;
using Rasid.Domain.Invoices;
using Rasid.Domain.Items;
using Rasid.Domain.Tenancy;
using Rasid.Infrastructure.Identity;
using Rasid.Infrastructure.Invoices;
using Rasid.Infrastructure.Persistence;
using Rasid.Infrastructure.Stock;

namespace Rasid.Infrastructure.Demo;

/// <summary>
/// The sample company behind the live demo's button. Every visitor shares it, so it is wiped and filled again the
/// first time someone asks for it on a new day (company time). That check runs on the click itself, not on a timer:
/// the demo host stops the app when nobody is using it, and a timer would not fire.
/// </summary>
public sealed partial class DemoCompany(
    RasidDbContext db,
    UserManager<AppUser> users,
    ITenantScope scope,
    TimeProvider clock,
    WarehouseService warehouses,
    ItemService items,
    CustomerService customers,
    StockService stock,
    InvoiceService invoices,
    InvoicePosting posting,
    DailySummaryWriter summaries,
    ILogger<DemoCompany> log)
{
    /// <summary>The .invalid domain can never be a real mailbox; sign-up refuses it so nobody can take the address.</summary>
    public const string EmailDomain = "rasid.invalid";

    public const string Email = "demo@" + EmailDomain;

    private const string CompanyName = "مؤسسة الواحة لقطع غيار السيارات (بيانات تجريبية)";
    private const string TimeZone = "Africa/Cairo";
    private const int Days = 13;

    public static bool IsDemoEmail(string email) =>
        email.Trim().EndsWith("@" + EmailDomain, StringComparison.OrdinalIgnoreCase);

    /// <summary>Returns the demo owner, filling the company first when it is missing or from an earlier day.</summary>
    public async Task<SignedInUser> EnsureFreshAsync(CancellationToken ct)
    {
        // One filler at a time across every app instance. The lock belongs to this connection and ends with it.
        await using var lockConnection = new SqlConnection(db.Database.GetConnectionString());
        await lockConnection.OpenAsync(ct);
        await using (var take = lockConnection.CreateCommand())
        {
            take.CommandText = "DECLARE @r int; EXEC @r = sp_getapplock @Resource = 'rasid-demo', @LockMode = 'Exclusive', @LockOwner = 'Session', @LockTimeout = 120000; SELECT @r;";
            if ((int)(await take.ExecuteScalarAsync(ct))! < 0)
            {
                throw new TimeoutException("Another request is still filling the demo company.");
            }
        }

        var today = LocalCalendar.Today(clock.GetUtcNow(), TimeZone);
        var current = await db.Tenants.AsNoTracking()
            .Where(t => t.IsDemo)
            .Select(t => new { t.Id, t.DemoSeededOn })
            .ToListAsync(ct);

        if (current is [{ } fresh] && fresh.DemoSeededOn == today)
        {
            var owner = await db.Memberships.AsNoTracking().SingleAsync(m => m.TenantId == fresh.Id && m.Role == Role.Owner, ct);
            return new SignedInUser(owner.UserId, fresh.Id, Role.Owner);
        }

        foreach (var old in current)
        {
            await WipeAsync(old.Id, ct);
        }

        var user = await SeedAsync(today, ct);
        LogSeeded(user.TenantId, today);
        return user;
    }

    private async Task WipeAsync(Guid tenantId, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var userIds = await db.Memberships.AsNoTracking().Where(m => m.TenantId == tenantId).Select(m => m.UserId).ToListAsync(ct);

        // Children before parents: every foreign key here is Restrict on purpose, so nothing real is ever deleted by a cascade.
        await db.Database.ExecuteSqlAsync($"DELETE FROM AuditEntries WHERE TenantId = {tenantId}", ct);
        await db.Database.ExecuteSqlAsync($"DELETE FROM DailySummaries WHERE TenantId = {tenantId}", ct);
        await db.Database.ExecuteSqlAsync($"DELETE FROM DocumentCounters WHERE TenantId = {tenantId}", ct);
        await db.Database.ExecuteSqlAsync($"DELETE l FROM InvoiceLines l JOIN Invoices i ON i.Id = l.InvoiceId WHERE i.TenantId = {tenantId}", ct);
        await db.Database.ExecuteSqlAsync($"DELETE FROM Invoices WHERE TenantId = {tenantId}", ct);
        await db.Database.ExecuteSqlAsync($"DELETE FROM StockMovements WHERE TenantId = {tenantId}", ct);
        await db.Database.ExecuteSqlAsync($"DELETE FROM StockBalances WHERE TenantId = {tenantId}", ct);
        await db.Database.ExecuteSqlAsync($"DELETE FROM Items WHERE TenantId = {tenantId}", ct);
        await db.Database.ExecuteSqlAsync($"DELETE FROM Customers WHERE TenantId = {tenantId}", ct);
        await db.Database.ExecuteSqlAsync($"DELETE FROM Invitations WHERE TenantId = {tenantId}", ct);
        await db.Database.ExecuteSqlAsync($"DELETE FROM Warehouses WHERE TenantId = {tenantId}", ct);
        await db.Database.ExecuteSqlAsync($"DELETE FROM TenantMemberships WHERE TenantId = {tenantId}", ct);
        foreach (var userId in userIds)
        {
            await db.Database.ExecuteSqlAsync($"DELETE FROM AspNetUsers WHERE Id = {userId}", ct);
        }

        await db.Database.ExecuteSqlAsync($"DELETE FROM Tenants WHERE Id = {tenantId} AND IsDemo = 1", ct);
        await transaction.CommitAsync(ct);
    }

    private async Task<SignedInUser> SeedAsync(DateOnly today, CancellationToken ct)
    {
        var firstDay = today.AddDays(-Days);
        var user = new AppUser { Id = Guid.CreateVersion7(), UserName = Email, Email = Email, EmailConfirmed = true };
        var tenant = Tenant.CreateDemo(CompanyName, Country.Egypt, "ar");

        using (At(firstDay, 8, 30))
        {
            // Nobody signs in with a password: the account is only reachable through the demo button.
            var created = await users.CreateAsync(user, Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)) + "aA1!");
            if (!created.Succeeded)
            {
                throw new InvalidOperationException("Could not create the demo user: " + string.Join(", ", created.Errors.Select(e => e.Code)));
            }

            db.Tenants.Add(tenant);
            db.Memberships.Add(new TenantMembership(tenant.Id, user.Id, Role.Owner));
            await db.SaveChangesAsync(ct);
        }

        using (scope.Enter(tenant.Id, user.Id, Role.Owner))
        {
            await FillAsync(firstDay, ct);

            var saved = await db.Tenants.SingleAsync(t => t.Id == tenant.Id, ct);
            saved.MarkDemoSeeded(today);
            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();

            await summaries.WriteMissingAsync(ct);
        }

        return new SignedInUser(user.Id, tenant.Id, Role.Owner);
    }

    private async Task FillAsync(DateOnly firstDay, CancellationToken ct)
    {
        Guid main, shop;
        var catalogue = new List<(Guid Id, decimal Price, string Sku)>();
        var buyers = new List<Guid>();

        using (At(firstDay, 9, 0))
        {
            main = Value(await warehouses.CreateAsync(new SaveWarehouse("MAIN", "المخزن الرئيسي - العاشر من رمضان"), ct)).Id;
            shop = Value(await warehouses.CreateAsync(new SaveWarehouse("NSR", "فرع مدينة نصر"), ct)).Id;

            foreach (var (details, _) in Catalogue)
            {
                var item = Value(await items.CreateAsync(details, ct));
                catalogue.Add((item.Id, details.SalePrice, details.Sku));
            }

            foreach (var (name, phone, taxNumber) in Buyers)
            {
                buyers.Add(Value(await customers.CreateAsync(new CustomerDetails(name, phone, taxNumber, true), ct)).Id);
            }
        }

        using (At(firstDay, 11, 15))
        {
            for (var i = 0; i < catalogue.Count; i++)
            {
                Check(await stock.ReceiveAsync(main, catalogue[i].Id, Catalogue[i].Received, "إذن استلام من المورد رقم 1042", ct));
            }
        }

        using (At(firstDay.AddDays(1), 10, 0))
        {
            for (var i = 0; i < catalogue.Count; i++)
            {
                var toShop = Math.Floor(Catalogue[i].Received * 0.6m);
                Check(await stock.TransferAsync(main, shop, catalogue[i].Id, toShop, "تحويل لتجهيز الفرع", ct));
            }
        }

        // Fixed numbers rather than chance, so every day's demo shows the same story and the tests can rely on it.
        var random = new Random(20261218);
        int[] perDay = [2, 3, 1, 2, 4, 2, 3, 1, 3, 2, 2];
        var brakePads = catalogue.Single(c => c.Sku == "BRK-PAD");
        var everyday = catalogue.Where(c => c.Sku != "BRK-PAD").ToList();
        var toCancel = Guid.Empty;

        for (var d = 0; d < perDay.Length; d++)
        {
            var day = firstDay.AddDays(2 + d);
            for (var n = 0; n < perDay[d]; n++)
            {
                var lines = everyday
                    .OrderBy(_ => random.Next())
                    .Take(random.Next(1, 4))
                    .Select(c => new InvoiceLineInput(c.Id, random.Next(1, 4), c.Price))
                    .ToList();
                if (n == 0 && d % 3 == 1)
                {
                    // The brake pads sell steadily and end under their minimum, so the reorder list is never empty.
                    lines.Add(new InvoiceLineInput(brakePads.Id, 2, brakePads.Price));
                }

                Guid? buyer = random.Next(3) == 0 ? null : buyers[random.Next(buyers.Count)];
                var issued = await IssueAsync(day, 10 + (n * 3) + random.Next(0, 2), random.Next(0, 60), buyer, shop, lines, ct);
                if (d == 4 && n == 1)
                {
                    toCancel = issued;
                }
            }

            if (d == 5 && toCancel != Guid.Empty)
            {
                using (At(day, 17, 40))
                {
                    Post(await posting.CancelAsync(toCancel, "العميل رجّع البضاعة في نفس الأسبوع", null, ct));
                }
            }

            if (d == 8)
            {
                using (At(day, 19, 5))
                {
                    var plugs = catalogue.Single(c => c.Sku == "SPK-PLG").Id;
                    var seen = await db.StockBalances.AsNoTracking().Where(b => b.WarehouseId == main && b.ItemId == plugs).Select(b => b.Quantity).SingleAsync(ct);
                    Check(await stock.AdjustAsync(main, plugs, seen - 2, seen, "عجز في الجرد الأسبوعي", ct));
                }
            }
        }

        using (Shift(-TimeSpan.FromHours(2)))
        {
            var oil = catalogue.Single(c => c.Sku == "OIL-5W30");
            var draft = await invoices.CreateAsync(new DraftInput(buyers[0], shop, [new InvoiceLineInput(oil.Id, 4, oil.Price)]), ct);
            if (draft is not DraftResult.Saved)
            {
                throw new InvalidOperationException("Demo draft was refused: " + draft);
            }
        }

    }

    private async Task<Guid> IssueAsync(
        DateOnly day, int hour, int minute, Guid? buyer, Guid warehouse, List<InvoiceLineInput> lines, CancellationToken ct)
    {
        using var _ = At(day, hour, minute);
        if (await invoices.CreateAsync(new DraftInput(buyer, warehouse, lines), ct) is not DraftResult.Saved saved)
        {
            throw new InvalidOperationException("Demo invoice was refused.");
        }

        var result = await posting.IssueAsync(saved.Invoice.Id, null, ct);
        if (result is PostResult.Shortage)
        {
            // The shop ran out of something on this made-up day; a real shop would not issue it either.
            await invoices.DeleteAsync(saved.Invoice.Id, ct);
            return Guid.Empty;
        }

        Post(result);
        return saved.Invoice.Id;
    }

    private static IDisposable At(DateOnly day, int hour, int minute)
    {
        var target = LocalCalendar.StartUtc(day, TimeZone).AddHours(hour).AddMinutes(minute);
        return Shift(target - TimeProvider.System.GetUtcNow());
    }

    private static IDisposable Shift(TimeSpan offset) => ShiftableClock.Shift(offset);

    private static T Value<T>(SaveResult<T> result) =>
        result is SaveResult<T>.Saved saved ? saved.Value : throw new InvalidOperationException("Demo data was refused: " + result);

    private static void Check(StockResult result)
    {
        if (result is not StockResult.Done)
        {
            throw new InvalidOperationException("Demo stock movement was refused: " + result);
        }
    }

    private static void Post(PostResult result)
    {
        if (result is not PostResult.Done)
        {
            throw new InvalidOperationException("Demo invoice step was refused: " + result);
        }
    }

    private static readonly (ItemDetails Details, decimal Received)[] Catalogue =
    [
        (new ItemDetails("OIL-5W30", "زيت محرك 5W-30 عبوة 4 لتر", "Engine oil 5W-30, 4 L", Unit.Piece, 1150m, 10m), 60m),
        (new ItemDetails("FLT-OIL", "فلتر زيت", "Oil filter", Unit.Piece, 180m, 15m), 80m),
        (new ItemDetails("FLT-AIR", "فلتر هواء", "Air filter", Unit.Piece, 260m, 12m), 50m),
        (new ItemDetails("BRK-PAD", "تيل فرامل أمامي", "Front brake pads", Unit.Set, 950m, 6m), 14m),
        (new ItemDetails("SPK-PLG", "بوجيه إيريديوم", "Iridium spark plug", Unit.Piece, 320m, 20m), 100m),
        (new ItemDetails("BAT-70", "بطارية 70 أمبير", "Battery 70 Ah", Unit.Piece, 4200m, 3m), 12m),
        (new ItemDetails("WPR-BLD", "مساحات زجاج أمامي", "Front wiper blades", Unit.Set, 240m, 10m), 40m),
        (new ItemDetails("CLT-1L", "مياه رادياتير", "Coolant", Unit.Litre, 150m, 12m), 48m),
        (new ItemDetails("BLT-TIM", "سير كاتينة", "Timing belt", Unit.Piece, 1350m, 4m), 12m),
        (new ItemDetails("LMP-H4", "لمبة فانوس H4", "Headlight bulb H4", Unit.Piece, 140m, 15m), 60m),
    ];

    // Made-up workshops with made-up numbers.
    private static readonly (string Name, string? Phone, string? TaxNumber)[] Buyers =
    [
        ("ورشة الأمانة لصيانة السيارات", "01000000101", null),
        ("مركز النجمة لخدمة السيارات", "01000000202", "100200300"),
        ("ورشة الحاج سيد للميكانيكا", null, null),
        ("شركة المسافر للنقل الخفيف", "0222222333", "400500600"),
    ];

    [LoggerMessage(Level = LogLevel.Information, Message = "Demo company {TenantId} filled for {Day}")]
    private partial void LogSeeded(Guid tenantId, DateOnly day);
}

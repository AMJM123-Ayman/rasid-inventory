using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Rasid.Application.Abstractions;
using Rasid.Domain.Audit;
using Rasid.Domain.Customers;
using Rasid.Domain.Invitations;
using Rasid.Domain.Invoices;
using Rasid.Domain.Items;
using Rasid.Domain.Tenancy;
using Rasid.Domain.Warehouses;

namespace Rasid.Infrastructure.Audit;

/// <summary>
/// Adds an audit row for every audited record in the same save, so a change and its record of who made it
/// commit together or not at all. Stock movements are not here: that table already is an insert-only log.
/// </summary>
public sealed class AuditInterceptor(ICurrentTenant tenant, TimeProvider time) : SaveChangesInterceptor
{
    // Keys, concurrency tokens and the who/when columns the entry itself already carries, plus secrets.
    private static readonly HashSet<string> Hidden = ["Id", "TenantId", "UserId", "Version", "TokenHash"];

    private static readonly JsonSerializerOptions Json = new()
    {
        Converters = { new JsonStringEnumConverter() },
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    // Rows added for the save in progress; taken back out if it fails, so a retry in the same context does not write them twice.
    private readonly List<AuditEntry> _pending = [];

    public override void SaveChangesFailed(DbContextErrorEventData eventData) => Forget(eventData.Context);

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        Forget(eventData.Context);
        return Task.CompletedTask;
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        _pending.Clear();
        return result;
    }

    public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        _pending.Clear();
        return ValueTask.FromResult(result);
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Record(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Record(eventData.Context);
        return ValueTask.FromResult(result);
    }

    private void Record(DbContext? context)
    {
        // Sign-up creates the company before there is one in context; nothing before that point is audited.
        if (context is null || !tenant.HasTenant)
        {
            return;
        }

        var now = time.GetUtcNow();
        var described = context.ChangeTracker.Entries()
            .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .Select(e => (Entry: e, What: Describe(e)))
            .Where(x => x.What is not null)
            .ToList();
        // Accepting an invitation: nobody is signed in yet, but the membership in the same save says who it is.
        var actor = tenant.HasUser ? tenant.UserId : described.Select(x => x.What!.ActorWhenNobody).FirstOrDefault(a => a is not null);

        var entries = new List<AuditEntry>();
        foreach (var (entry, what) in described)
        {
            var changes = Changes(entry);
            var action = ActionOf(entry, what!);
            // A save that touched only hidden columns (a new row version, say) is not a change anyone made.
            // Accepting an invitation only sets a time, which is hidden, but is still worth a line.
            if (action == AuditActions.Updated && changes.Count == 0)
            {
                continue;
            }

            entries.Add(AuditEntry.Record(
                tenant.TenantId, actor, what!.Entity, what.Id, what.Label, action, JsonSerializer.Serialize(changes, Json), now));
        }

        context.AddRange(entries);
        _pending.AddRange(entries);
    }

    private void Forget(DbContext? context)
    {
        foreach (var entry in _pending)
        {
            if (context?.Entry(entry) is { State: EntityState.Added } tracked)
            {
                tracked.State = EntityState.Detached;
            }
        }

        _pending.Clear();
    }

    private Target? Describe(EntityEntry entry) => entry.Entity switch
    {
        Item i => new Target("Item", i.Id.ToString(), i.Sku),
        Warehouse w => new Target("Warehouse", w.Id.ToString(), w.Code),
        Customer c => new Target("Customer", c.Id.ToString(), c.Name),
        Invoice i => new Target("Invoice", i.Id.ToString(), i.Number),
        Invitation i => new Target("Invitation", i.Id.ToString(), i.Email),
        TenantMembership m when m.TenantId == tenant.TenantId => new Target("Member", m.UserId.ToString(), null, m.UserId),
        Tenant t when t.Id == tenant.TenantId => new Target("Company", t.Id.ToString(), t.Name),
        _ => null,
    };

    private static string ActionOf(EntityEntry entry, Target what)
    {
        switch (entry.State)
        {
            case EntityState.Added:
                return what.Entity == "Member" ? AuditActions.Joined : AuditActions.Created;
            case EntityState.Deleted:
                return AuditActions.Deleted;
        }

        if (entry.Entity is Invoice invoice && entry.Property(nameof(Invoice.Status)).IsChangedValue())
        {
            return invoice.Status switch
            {
                InvoiceStatus.Issued => AuditActions.Issued,
                InvoiceStatus.Cancelled => AuditActions.Cancelled,
                _ => AuditActions.Updated,
            };
        }

        return entry.Entity is Invitation { AcceptedAtUtc: not null } && entry.Property(nameof(Invitation.AcceptedAtUtc)).IsChangedValue()
            ? AuditActions.Accepted
            : AuditActions.Updated;
    }

    private static Dictionary<string, Change> Changes(EntityEntry entry)
    {
        var changes = new Dictionary<string, Change>();
        foreach (var property in entry.Properties)
        {
            var name = property.Metadata.Name;
            if (Hidden.Contains(name) || name.EndsWith("ByUserId", StringComparison.Ordinal) || name.EndsWith("AtUtc", StringComparison.Ordinal)
                || property.Metadata.ClrType == typeof(byte[]))
            {
                continue;
            }

            switch (entry.State)
            {
                case EntityState.Added when property.CurrentValue is not null:
                    changes[name] = new Change(null, property.CurrentValue);
                    break;
                case EntityState.Deleted when property.OriginalValue is not null:
                    changes[name] = new Change(property.OriginalValue, null);
                    break;
                case EntityState.Modified when property.IsChangedValue():
                    changes[name] = new Change(property.OriginalValue, property.CurrentValue);
                    break;
            }
        }

        return changes;
    }

    private sealed record Target(string Entity, string Id, string? Label, Guid? ActorWhenNobody = null);

    private sealed record Change(
        [property: JsonPropertyName("old")] object? Old,
        [property: JsonPropertyName("new")] object? New);
}

internal static class PropertyEntryExtensions
{
    // Compare values, not IsModified: Update() marks every property modified even when nothing changed.
    public static bool IsChangedValue(this PropertyEntry property) => !Equals(property.OriginalValue, property.CurrentValue);
}

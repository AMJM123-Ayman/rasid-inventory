using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Rasid.Application.Common;
using Rasid.Infrastructure.Persistence;

namespace Rasid.Infrastructure.Audit;

public sealed record AuditChange(JsonElement? Old, JsonElement? New);

public sealed record AuditRow(
    Guid Id,
    DateTimeOffset AtUtc,
    Guid? UserId,
    string? UserEmail,
    string Entity,
    string EntityId,
    string? Label,
    string Action,
    IReadOnlyDictionary<string, AuditChange> Changes);

/// <summary>Reads the log for the Owner. The company filter on AuditEntries keeps other companies' rows out.</summary>
public sealed class AuditQueries(RasidDbContext db)
{
    public static readonly IReadOnlyList<string> Entities = ["Invoice", "Item", "Customer", "Warehouse", "Invitation", "Member", "Company"];

    public async Task<PagedResult<AuditRow>> ListAsync(string? entity, PageRequest page, CancellationToken ct)
    {
        var entries = db.AuditEntries.AsNoTracking();
        if (!string.IsNullOrEmpty(entity))
        {
            entries = entries.Where(a => a.Entity == entity);
        }

        var total = await entries.CountAsync(ct);
        var rows = await (
                from a in entries
                join u in db.Users on a.UserId equals u.Id into users
                from u in users.DefaultIfEmpty()
                orderby a.AtUtc descending, a.Id descending
                select new { a.Id, a.AtUtc, a.UserId, Email = u == null ? null : u.Email, a.Entity, a.EntityId, a.Label, a.Action, a.Changes })
            .Skip(page.Skip)
            .Take(page.PageSize)
            .ToListAsync(ct);

        // Member entries are about a person, named by their user id; show their email instead.
        var memberIds = rows.Where(r => r.Entity == "Member" && r.Label is null)
            .Select(r => Guid.TryParse(r.EntityId, out var id) ? id : Guid.Empty)
            .Distinct()
            .ToList();
        var emails = memberIds.Count == 0
            ? []
            : await db.Users.AsNoTracking().Where(u => memberIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id.ToString(), u => u.Email, ct);

        return new PagedResult<AuditRow>(
            [.. rows.Select(r => new AuditRow(
                r.Id, r.AtUtc, r.UserId, r.Email, r.Entity, r.EntityId, r.Label ?? emails.GetValueOrDefault(r.EntityId), r.Action, Parse(r.Changes)))],
            total,
            page.Page,
            page.PageSize);
    }

    private static Dictionary<string, AuditChange> Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.EnumerateObject().ToDictionary(
            p => p.Name,
            p => new AuditChange(Value(p.Value, "old"), Value(p.Value, "new")));
    }

    private static JsonElement? Value(JsonElement change, string name) =>
        change.TryGetProperty(name, out var v) && v.ValueKind != JsonValueKind.Null ? v.Clone() : null;
}

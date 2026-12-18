using Rasid.Domain.Tenancy;

namespace Rasid.Domain.Audit;

/// <summary>
/// One recorded change: who did what to which record, and the values before and after.
/// Written in the same save as the change itself and never edited afterwards.
/// </summary>
public sealed class AuditEntry : ITenantOwned
{
    public const int EntityMaxLength = 40;
    public const int EntityIdMaxLength = 64;
    public const int LabelMaxLength = 200;
    public const int ActionMaxLength = 20;

    private AuditEntry()
    {
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    /// <summary>Null when nobody was signed in, such as a background job.</summary>
    public Guid? UserId { get; private set; }

    public string Entity { get; private set; } = "";

    public string EntityId { get; private set; } = "";

    /// <summary>SKU, code, number or name at the time, so an entry about a deleted record still says what it was.</summary>
    public string? Label { get; private set; }

    public string Action { get; private set; } = "";

    /// <summary>JSON object: field name to <c>{ "old": ..., "new": ... }</c>.</summary>
    public string Changes { get; private set; } = "{}";

    public DateTimeOffset AtUtc { get; private set; }

    public static AuditEntry Record(
        Guid tenantId, Guid? userId, string entity, string entityId, string? label, string action, string changes, DateTimeOffset now) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            UserId = userId,
            Entity = entity,
            EntityId = entityId,
            Label = label is { Length: > LabelMaxLength } ? label[..LabelMaxLength] : label,
            Action = action,
            Changes = changes,
            AtUtc = now,
        };
}

public static class AuditActions
{
    public const string Created = "Created";
    public const string Updated = "Updated";
    public const string Deleted = "Deleted";
    public const string Issued = "Issued";
    public const string Cancelled = "Cancelled";
    public const string Accepted = "Accepted";
    public const string Joined = "Joined";
}

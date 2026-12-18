using Microsoft.EntityFrameworkCore;
using Rasid.Application.Abstractions;
using Rasid.Domain.Tenancy;

namespace Rasid.Application.Company;

public sealed record CompanyDto(string Name, Country Country, string Currency, decimal VatRate, string TimeZone, string DefaultLanguage);

public sealed record CompanySettings(string Name, decimal VatRate, string DefaultLanguage);

public sealed class CompanyService(IRasidDb db, ICurrentTenant tenant)
{
    public Task<CompanyDto> GetAsync(CancellationToken ct)
    {
        var tenantId = tenant.TenantId;
        return db.Tenants.AsNoTracking()
            .Where(t => t.Id == tenantId)
            .Select(t => new CompanyDto(t.Name, t.Country, t.Currency, t.VatRate, t.TimeZone, t.DefaultLanguage))
            .SingleAsync(ct);
    }

    /// <summary>
    /// No row version here: only the Owner edits these and a company has one Owner, so two people
    /// cannot be overwriting each other.
    /// </summary>
    public async Task<CompanyDto> UpdateAsync(CompanySettings settings, CancellationToken ct)
    {
        var tenantId = tenant.TenantId;
        var company = await db.Tenants.SingleAsync(t => t.Id == tenantId, ct);
        company.UpdateSettings(settings.Name, settings.VatRate, settings.DefaultLanguage);
        await db.SaveChangesAsync(ct);
        return await GetAsync(ct);
    }
}

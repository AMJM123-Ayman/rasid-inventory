using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Rasid.Application.Company;
using Rasid.Application.Security;
using Rasid.Domain.Tenancy;
using Rasid.Web.Infrastructure;

namespace Rasid.Web.Api.Company;

public sealed record SaveCompanyRequest(
    [Required, StringLength(Tenant.NameMaxLength)] string Name,
    [Range(typeof(decimal), "0", "99.99"), MaxDecimals(2)] decimal VatRate,
    [Required, RegularExpression("^(ar|en)$")] string DefaultLanguage);

[ApiController]
[Route("api/v1/company")]
[RequirePermission(Permission.ManageCompany)]
public sealed class CompanyController(CompanyService company) : ControllerBase
{
    [HttpGet]
    public Task<CompanyDto> Get(CancellationToken ct) => company.GetAsync(ct);

    /// <summary>Name, VAT rate and language. Country, currency and time zone are fixed at sign-up.</summary>
    [HttpPut]
    public Task<CompanyDto> Update(SaveCompanyRequest request, CancellationToken ct) =>
        company.UpdateAsync(new CompanySettings(request.Name, request.VatRate, request.DefaultLanguage), ct);
}

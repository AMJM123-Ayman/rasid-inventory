using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Rasid.Application.Common;
using Rasid.Application.Customers;
using Rasid.Application.Security;
using Rasid.Domain.Customers;
using Rasid.Web.Infrastructure;

namespace Rasid.Web.Api.Customers;

public sealed record SaveCustomerRequest(
    [Required, StringLength(Customer.NameMaxLength)] string Name,
    [StringLength(Customer.PhoneMaxLength)] string? Phone,
    [StringLength(Customer.TaxNumberMaxLength)] string? TaxNumber,
    bool IsActive = true,
    string? Version = null);

[ApiController]
[Route("api/v1/customers")]
[RequirePermission(Permission.ManageCustomers)]
public sealed class CustomersController(CustomerService customers) : ControllerBase
{
    [HttpGet]
    public Task<PagedResult<CustomerDto>> List(string? q, int page = 1, int pageSize = PageRequest.DefaultSize, CancellationToken ct = default) =>
        customers.ListAsync(q, new PageRequest(page, pageSize), ct);

    [HttpGet("{id:guid}", Name = nameof(GetCustomer))]
    public async Task<ActionResult<CustomerDto>> GetCustomer(Guid id, CancellationToken ct) =>
        await customers.GetAsync(id, ct) is { } customer ? customer : NotFound();

    [HttpPost]
    public async Task<IActionResult> Create(SaveCustomerRequest request, CancellationToken ct)
    {
        var saved = (SaveResult<CustomerDto>.Saved)await customers.CreateAsync(ToDetails(request), ct);
        return CreatedAtRoute(nameof(GetCustomer), new { id = saved.Value.Id }, saved.Value);
    }

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, SaveCustomerRequest request, CancellationToken ct)
    {
        if (!RowVersion.TryParse(request.Version, out var version))
        {
            ModelState.AddModelError(nameof(request.Version), "Send the version you read, so a newer edit is not overwritten.");
            return ValidationProblem();
        }

        return await customers.UpdateAsync(id, ToDetails(request), version, ct) switch
        {
            SaveResult<CustomerDto>.Saved saved => Ok(saved.Value),
            SaveResult<CustomerDto>.NotFound => NotFound(),
            _ => Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "Customer changed",
                detail: "Someone saved this customer after you opened it. Reload and try again."),
        };
    }

    private static CustomerDetails ToDetails(SaveCustomerRequest r) => new(r.Name, r.Phone, r.TaxNumber, r.IsActive);
}

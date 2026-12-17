using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Rasid.Application.Common;
using Rasid.Application.Customers;
using Rasid.Application.Security;
using Rasid.Web.Infrastructure;

namespace Rasid.Web.Screens;

[Route("{culture:culture}/customers")]
[RequirePermission(Permission.ManageCustomers)]
public sealed class CustomerScreensController(CustomerService customers, IStringLocalizer<SharedResource> text) : ScreenController
{
    [HttpGet("")]
    public async Task<IActionResult> Index(string? q, int page = 1, CancellationToken ct = default)
    {
        ViewData["Search"] = q;
        return View(await customers.ListAsync(q, new PageRequest(page), ct));
    }

    [HttpGet("new")]
    public IActionResult Create() => View("Edit", new CustomerForm());

    [HttpPost("new")]
    public async Task<IActionResult> Create(CustomerForm form, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            return View("Edit", form);
        }

        var saved = (SaveResult<CustomerDto>.Saved)await customers.CreateAsync(ToDetails(form), ct);
        TempData["Saved"] = saved.Value.Name;
        return LocalRedirect($"/{Culture}/customers");
    }

    [HttpGet("{id:guid}/edit")]
    public async Task<IActionResult> Edit(Guid id, CancellationToken ct) =>
        await customers.GetAsync(id, ct) is { } customer ? View(ToForm(customer)) : NotFound();

    [HttpPost("{id:guid}/edit")]
    public async Task<IActionResult> Edit(Guid id, CustomerForm form, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            return View(form);
        }

        if (!RowVersion.TryParse(form.Version, out var version))
        {
            return BadRequest();
        }

        switch (await customers.UpdateAsync(id, ToDetails(form), version, ct))
        {
            case SaveResult<CustomerDto>.Saved saved:
                TempData["Saved"] = saved.Value.Name;
                return LocalRedirect($"/{Culture}/customers");
            case SaveResult<CustomerDto>.Stale when await customers.GetAsync(id, ct) is { } latest:
                ModelState.Clear();
                ModelState.AddModelError("", text["CustomerChanged"]);
                return View(ToForm(latest));
            default:
                return NotFound();
        }
    }

    private static CustomerDetails ToDetails(CustomerForm f) => new(f.Name, f.Phone, f.TaxNumber, f.IsActive);

    private static CustomerForm ToForm(CustomerDto c) =>
        new() { Name = c.Name, Phone = c.Phone, TaxNumber = c.TaxNumber, IsActive = c.IsActive, Version = c.Version };
}

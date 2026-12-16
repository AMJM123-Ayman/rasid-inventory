using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Rasid.Application.Common;
using Rasid.Application.Security;
using Rasid.Application.Warehouses;
using Rasid.Web.Infrastructure;

namespace Rasid.Web.Screens;

[Route("{culture:culture}/warehouses")]
public sealed class WarehouseScreensController(WarehouseService warehouses, IStringLocalizer<SharedResource> text) : ScreenController
{
    [HttpGet("")]
    [RequirePermission(Permission.ReadCatalog)]
    public async Task<IActionResult> Index(int page = 1, CancellationToken ct = default) =>
        View(await warehouses.ListAsync(new PageRequest(page), ct));

    [HttpGet("new")]
    [RequirePermission(Permission.ManageCatalog)]
    public IActionResult Create() => View("Edit", new WarehouseForm());

    [HttpPost("new")]
    [RequirePermission(Permission.ManageCatalog)]
    public async Task<IActionResult> Create(WarehouseForm form, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            return View("Edit", form);
        }

        var result = await warehouses.CreateAsync(new SaveWarehouse(form.Code, form.Name, form.IsActive), ct);
        return Finish(result, form, id: null);
    }

    [HttpGet("{id:guid}/edit")]
    [RequirePermission(Permission.ManageCatalog)]
    public async Task<IActionResult> Edit(Guid id, CancellationToken ct)
    {
        var warehouse = await warehouses.GetAsync(id, ct);
        return warehouse is null ? NotFound() : View(ToForm(warehouse));
    }

    [HttpPost("{id:guid}/edit")]
    [RequirePermission(Permission.ManageCatalog)]
    public async Task<IActionResult> Edit(Guid id, WarehouseForm form, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            return View(form);
        }

        if (!RowVersion.TryParse(form.Version, out var version))
        {
            return BadRequest();
        }

        var result = await warehouses.UpdateAsync(id, new SaveWarehouse(form.Code, form.Name, form.IsActive), version, ct);
        if (result is SaveResult<WarehouseDto>.Stale)
        {
            // Show what is saved now, so the user can redo their change on top of it.
            var latest = await warehouses.GetAsync(id, ct);
            if (latest is null)
            {
                return NotFound();
            }

            ModelState.Clear();
            ModelState.AddModelError("", text["WarehouseChanged"]);
            return View(ToForm(latest));
        }

        return Finish(result, form, id);
    }

    private IActionResult Finish(SaveResult<WarehouseDto> result, WarehouseForm form, Guid? id)
    {
        switch (result)
        {
            case SaveResult<WarehouseDto>.Saved saved:
                TempData["Saved"] = saved.Value.Code;
                return LocalRedirect($"/{Culture}/warehouses");
            case SaveResult<WarehouseDto>.Duplicate:
                ModelState.AddModelError(nameof(form.Code), text["CodeTaken"]);
                return View("Edit", form);
            case SaveResult<WarehouseDto>.NotFound:
                return NotFound();
            default:
                throw new InvalidOperationException($"Unexpected save result for warehouse {id}.");
        }
    }

    private static WarehouseForm ToForm(WarehouseDto w) =>
        new() { Code = w.Code, Name = w.Name, IsActive = w.IsActive, Version = w.Version };
}

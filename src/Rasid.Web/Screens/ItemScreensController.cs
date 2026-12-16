using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Rasid.Application.Common;
using Rasid.Application.Items;
using Rasid.Application.Security;
using Rasid.Domain.Items;
using Rasid.Web.Infrastructure;

namespace Rasid.Web.Screens;

[Route("{culture:culture}/items")]
public sealed class ItemScreensController(ItemService items, IStringLocalizer<SharedResource> text) : ScreenController
{
    [HttpGet("")]
    [RequirePermission(Permission.ReadCatalog)]
    public async Task<IActionResult> Index(string? q, int page = 1, CancellationToken ct = default)
    {
        ViewData["Search"] = q;
        return View(await items.ListAsync(q, new PageRequest(page), ct));
    }

    [HttpGet("new")]
    [RequirePermission(Permission.ManageCatalog)]
    public IActionResult Create() => View("Edit", new ItemForm());

    [HttpPost("new")]
    [RequirePermission(Permission.ManageCatalog)]
    public async Task<IActionResult> Create(ItemForm form, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            return View("Edit", form);
        }

        return Finish(await items.CreateAsync(ToDetails(form), ct), form);
    }

    [HttpGet("{id:guid}/edit")]
    [RequirePermission(Permission.ManageCatalog)]
    public async Task<IActionResult> Edit(Guid id, CancellationToken ct) =>
        await items.GetAsync(id, ct) is { } item ? View(ToForm(item)) : NotFound();

    [HttpPost("{id:guid}/edit")]
    [RequirePermission(Permission.ManageCatalog)]
    public async Task<IActionResult> Edit(Guid id, ItemForm form, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            return View(form);
        }

        if (!RowVersion.TryParse(form.Version, out var version))
        {
            return BadRequest();
        }

        var result = await items.UpdateAsync(id, ToDetails(form), version, ct);
        if (result is SaveResult<ItemDto>.Stale)
        {
            if (await items.GetAsync(id, ct) is not { } latest)
            {
                return NotFound();
            }

            ModelState.Clear();
            ModelState.AddModelError("", text["ItemChanged"]);
            return View(ToForm(latest));
        }

        return Finish(result, form);
    }

    private IActionResult Finish(SaveResult<ItemDto> result, ItemForm form)
    {
        switch (result)
        {
            case SaveResult<ItemDto>.Saved saved:
                TempData["Saved"] = saved.Value.Sku;
                return LocalRedirect($"/{Culture}/items");
            case SaveResult<ItemDto>.Duplicate:
                ModelState.AddModelError(nameof(form.Sku), text["SkuTaken"]);
                return View("Edit", form);
            case SaveResult<ItemDto>.NotFound:
                return NotFound();
            default:
                throw new InvalidOperationException("Unexpected save result for an item.");
        }
    }

    private static ItemDetails ToDetails(ItemForm f) =>
        new(f.Sku, f.NameAr, f.NameEn, f.Unit!.Value, f.SalePrice!.Value, f.ReorderLevel!.Value, f.IsActive);

    private static ItemForm ToForm(ItemDto i) => new()
    {
        Sku = i.Sku,
        NameAr = i.NameAr,
        NameEn = i.NameEn,
        Unit = i.Unit,
        SalePrice = i.SalePrice,
        ReorderLevel = i.ReorderLevel,
        IsActive = i.IsActive,
        Version = i.Version,
    };
}

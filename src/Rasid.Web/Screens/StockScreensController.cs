using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using Rasid.Application.Common;
using Rasid.Application.Security;
using Rasid.Application.Stock;
using Rasid.Infrastructure.Stock;
using Rasid.Web.Infrastructure;

namespace Rasid.Web.Screens;

/// <summary>Options for the warehouse and item pickers on the movement forms.</summary>
public sealed record MovementChoices(IReadOnlyList<SelectListItem> Warehouses, IReadOnlyList<SelectListItem> Items);

[Route("{culture:culture}/stock")]
public sealed class StockScreensController(StockService stock, StockQueries queries, IStringLocalizer<SharedResource> text) : ScreenController
{
    [HttpGet("")]
    [RequirePermission(Permission.ReadStock)]
    public async Task<IActionResult> Index(Guid? warehouseId, string? q, StockStatus? status, int page = 1, CancellationToken ct = default)
    {
        var filter = new StockFilter(warehouseId, q, status);
        ViewData["Filter"] = filter;
        ViewData["Choices"] = await ChoicesAsync(ct);
        ViewData["Overview"] = await queries.OverviewAsync(ct);
        ViewData["Recent"] = (await queries.MovementsAsync(null, null, new PageRequest(1, 4), ct)).Items;
        return View(await queries.BalancesAsync(filter, new PageRequest(page), ct));
    }

    [HttpGet("movements")]
    [RequirePermission(Permission.ReadStock)]
    public async Task<IActionResult> Movements(int page = 1, CancellationToken ct = default) =>
        View(await queries.MovementsAsync(null, null, new PageRequest(page), ct));

    [HttpGet("receipt")]
    [RequirePermission(Permission.PostStock)]
    public Task<IActionResult> Receipt(Guid? warehouseId, Guid? itemId, CancellationToken ct) =>
        MoveViewAsync(new MoveForm { WarehouseId = warehouseId, ItemId = itemId }, isReceipt: true, ct);

    [HttpPost("receipt")]
    [RequirePermission(Permission.PostStock)]
    public async Task<IActionResult> Receipt(MoveForm form, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            return await MoveViewAsync(form, isReceipt: true, ct);
        }

        var result = await stock.ReceiveAsync(form.WarehouseId!.Value, form.ItemId!.Value, form.Quantity!.Value, form.Reference, ct);
        return await FinishAsync(result, () => MoveViewAsync(form, isReceipt: true, ct), nameof(form.Quantity));
    }

    [HttpGet("issue")]
    [RequirePermission(Permission.PostStock)]
    public Task<IActionResult> Issue(Guid? warehouseId, Guid? itemId, CancellationToken ct) =>
        MoveViewAsync(new MoveForm { WarehouseId = warehouseId, ItemId = itemId }, isReceipt: false, ct);

    [HttpPost("issue")]
    [RequirePermission(Permission.PostStock)]
    public async Task<IActionResult> Issue(MoveForm form, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            return await MoveViewAsync(form, isReceipt: false, ct);
        }

        var result = await stock.IssueAsync(form.WarehouseId!.Value, form.ItemId!.Value, form.Quantity!.Value, form.Reference, ct);
        return await FinishAsync(result, () => MoveViewAsync(form, isReceipt: false, ct), nameof(form.Quantity));
    }

    [HttpGet("transfer")]
    [RequirePermission(Permission.PostStock)]
    public Task<IActionResult> Transfer(Guid? warehouseId, Guid? itemId, CancellationToken ct) =>
        TransferViewAsync(new TransferForm { FromWarehouseId = warehouseId, ItemId = itemId }, ct);

    [HttpPost("transfer")]
    [RequirePermission(Permission.PostStock)]
    public async Task<IActionResult> Transfer(TransferForm form, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            return await TransferViewAsync(form, ct);
        }

        var result = await stock.TransferAsync(form.FromWarehouseId!.Value, form.ToWarehouseId!.Value, form.ItemId!.Value, form.Quantity!.Value, form.Reference, ct);
        return await FinishAsync(result, () => TransferViewAsync(form, ct), nameof(form.Quantity));
    }

    /// <summary>
    /// A count is entered in two steps: pick the warehouse and item, then the page shows the current balance
    /// and remembers it, so a sale that happens while counting is noticed instead of overwritten.
    /// </summary>
    [HttpGet("adjustment")]
    [RequirePermission(Permission.PostStock)]
    public async Task<IActionResult> Adjustment(Guid? warehouseId, Guid? itemId, CancellationToken ct)
    {
        var form = new AdjustForm { WarehouseId = warehouseId, ItemId = itemId };
        if (warehouseId is { } w && itemId is { } i)
        {
            form.Seen = await queries.BalanceAsync(w, i, ct);
        }

        return await AdjustViewAsync(form, ct);
    }

    [HttpPost("adjustment")]
    [RequirePermission(Permission.PostStock)]
    public async Task<IActionResult> Adjustment(AdjustForm form, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            return await AdjustViewAsync(form, ct);
        }

        var result = await stock.AdjustAsync(form.WarehouseId!.Value, form.ItemId!.Value, form.Counted!.Value, form.Seen, form.Reason!, ct);
        if (result is StockResult.BalanceChanged changed)
        {
            // Show the new balance and keep what was typed, so the user can recount and save again.
            ModelState.Remove(nameof(form.Seen));
            form.Seen = changed.Current;
        }

        return await FinishAsync(result, () => AdjustViewAsync(form, ct), nameof(form.Counted));
    }

    private async Task<IActionResult> FinishAsync(StockResult result, Func<Task<IActionResult>> showForm, string quantityField)
    {
        switch (result)
        {
            case StockResult.Done:
                TempData["Moved"] = true;
                return LocalRedirect($"/{Culture}/stock/movements");
            case StockResult.NotFound:
                return NotFound();
            case StockResult.Inactive:
                ModelState.AddModelError("", text["MoveInactive"]);
                break;
            case StockResult.Shortage s:
                ModelState.AddModelError(quantityField, text["Shortage", Show.Quantity(s.Available)]);
                break;
            case StockResult.BalanceChanged c:
                ModelState.AddModelError("", text["CountOutOfDate", Show.Quantity(c.Current)]);
                break;
            case StockResult.NoChange:
                ModelState.AddModelError(quantityField, text["CountNoChange"]);
                break;
            case StockResult.SameWarehouse:
                ModelState.AddModelError("ToWarehouseId", text["SameWarehouse"]);
                break;
            default:
                throw new InvalidOperationException("Unknown stock result.");
        }

        return await showForm();
    }

    private async Task<IActionResult> MoveViewAsync(MoveForm form, bool isReceipt, CancellationToken ct)
    {
        ViewData["Choices"] = await ChoicesAsync(ct);
        ViewData["IsReceipt"] = isReceipt;
        return View("Move", form);
    }

    private async Task<IActionResult> TransferViewAsync(TransferForm form, CancellationToken ct)
    {
        ViewData["Choices"] = await ChoicesAsync(ct);
        return View("Transfer", form);
    }

    private async Task<IActionResult> AdjustViewAsync(AdjustForm form, CancellationToken ct)
    {
        ViewData["Choices"] = await ChoicesAsync(ct);
        return View("Adjust", form);
    }

    private async Task<MovementChoices> ChoicesAsync(CancellationToken ct)
    {
        var (warehouses, items) = await queries.ChoicesAsync(ct);
        return new MovementChoices(
            [.. warehouses.Select(w => new SelectListItem($"{w.Code} · {w.Name}", w.Id.ToString()))],
            [.. items.Select(i => new SelectListItem($"{i.Sku} · {Show.ItemName(i.NameAr, i.NameEn)}", i.Id.ToString()))]);
    }
}

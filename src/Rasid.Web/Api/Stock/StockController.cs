using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Rasid.Application.Common;
using Rasid.Application.Security;
using Rasid.Application.Stock;
using Rasid.Domain.Stock;
using Rasid.Infrastructure.Stock;
using Rasid.Web.Infrastructure;

namespace Rasid.Web.Api.Stock;

public sealed record MoveStockRequest(
    [Required] Guid? WarehouseId,
    [Required] Guid? ItemId,
    [Range(typeof(decimal), "0.001", "1000000000"), MaxDecimals(3)] decimal Quantity,
    [StringLength(StockMovement.ReferenceMaxLength)] string? Reference);

public sealed record TransferStockRequest(
    [Required] Guid? FromWarehouseId,
    [Required] Guid? ToWarehouseId,
    [Required] Guid? ItemId,
    [Range(typeof(decimal), "0.001", "1000000000"), MaxDecimals(3)] decimal Quantity,
    [StringLength(StockMovement.ReferenceMaxLength)] string? Reference);

public sealed record AdjustStockRequest(
    [Required] Guid? WarehouseId,
    [Required] Guid? ItemId,
    [Range(typeof(decimal), "0", "1000000000"), MaxDecimals(3)] decimal CountedQuantity,
    [Range(typeof(decimal), "0", "1000000000"), MaxDecimals(3)] decimal SeenQuantity,
    [Required, StringLength(StockMovement.ReferenceMaxLength)] string Reason);

public sealed record StockOperationResponse(Guid OperationId, IReadOnlyList<BalanceDto> Balances);

[ApiController]
[Route("api/v1/stock")]
public sealed class StockController(StockService stock, StockQueries queries) : ControllerBase
{
    [HttpGet]
    [RequirePermission(Permission.ReadStock)]
    public Task<StockPage> Balances(
        Guid? warehouseId, string? q, StockStatus? status, int page = 1, int pageSize = PageRequest.DefaultSize, CancellationToken ct = default) =>
        queries.BalancesAsync(new StockFilter(warehouseId, q, status), new PageRequest(page, pageSize), ct);

    [HttpGet("movements")]
    [RequirePermission(Permission.ReadStock)]
    public Task<PagedResult<MovementRow>> Movements(
        Guid? itemId, Guid? warehouseId, int page = 1, int pageSize = PageRequest.DefaultSize, CancellationToken ct = default) =>
        queries.MovementsAsync(itemId, warehouseId, new PageRequest(page, pageSize), ct);

    [HttpPost("receipts")]
    [RequirePermission(Permission.PostStock)]
    public async Task<IActionResult> Receive(MoveStockRequest r, CancellationToken ct) =>
        ToResponse(await stock.ReceiveAsync(r.WarehouseId!.Value, r.ItemId!.Value, r.Quantity, r.Reference, ct));

    [HttpPost("issues")]
    [RequirePermission(Permission.PostStock)]
    public async Task<IActionResult> Issue(MoveStockRequest r, CancellationToken ct) =>
        ToResponse(await stock.IssueAsync(r.WarehouseId!.Value, r.ItemId!.Value, r.Quantity, r.Reference, ct));

    [HttpPost("transfers")]
    [RequirePermission(Permission.PostStock)]
    public async Task<IActionResult> Transfer(TransferStockRequest r, CancellationToken ct) =>
        ToResponse(await stock.TransferAsync(r.FromWarehouseId!.Value, r.ToWarehouseId!.Value, r.ItemId!.Value, r.Quantity, r.Reference, ct));

    [HttpPost("adjustments")]
    [RequirePermission(Permission.PostStock)]
    public async Task<IActionResult> Adjust(AdjustStockRequest r, CancellationToken ct) =>
        ToResponse(await stock.AdjustAsync(r.WarehouseId!.Value, r.ItemId!.Value, r.CountedQuantity, r.SeenQuantity, r.Reason, ct));

    private IActionResult ToResponse(StockResult result) => result switch
    {
        StockResult.Done done => Ok(new StockOperationResponse(done.OperationId, done.Balances)),
        StockResult.NotFound => NotFound(),
        StockResult.Inactive => Problem(statusCode: StatusCodes.Status400BadRequest, title: "Inactive",
            detail: "The warehouse or item is inactive. Activate it before moving stock."),
        StockResult.Shortage s => Problem(statusCode: StatusCodes.Status409Conflict, title: "Not enough stock",
            detail: $"Only {s.Available} available. Nothing was saved."),
        StockResult.BalanceChanged c => Problem(statusCode: StatusCodes.Status409Conflict, title: "Balance changed",
            detail: $"The balance is now {c.Current}, not the one you counted against. Count again."),
        StockResult.NoChange => Problem(statusCode: StatusCodes.Status400BadRequest, title: "No change",
            detail: "The counted quantity equals the balance; nothing to adjust."),
        StockResult.SameWarehouse => Problem(statusCode: StatusCodes.Status400BadRequest, title: "Same warehouse",
            detail: "Choose two different warehouses."),
        _ => throw new InvalidOperationException("Unknown stock result."),
    };
}

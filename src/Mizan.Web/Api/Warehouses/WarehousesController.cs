using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Mizan.Application.Common;
using Mizan.Application.Security;
using Mizan.Application.Warehouses;
using Mizan.Domain.Warehouses;
using Mizan.Web.Infrastructure;

namespace Mizan.Web.Api.Warehouses;

public sealed record SaveWarehouseRequest(
    [Required, StringLength(Warehouse.CodeMaxLength)] string Code,
    [Required, StringLength(Warehouse.NameMaxLength)] string Name,
    bool IsActive = true);

[ApiController]
[Route("api/v1/warehouses")]
public sealed class WarehousesController(WarehouseService warehouses) : ControllerBase
{
    [HttpGet]
    [RequirePermission(Permission.ReadCatalog)]
    public Task<PagedResult<WarehouseDto>> List(int page = 1, int pageSize = PageRequest.DefaultSize, CancellationToken ct = default) =>
        warehouses.ListAsync(new PageRequest(page, pageSize), ct);

    [HttpGet("{id:guid}", Name = nameof(GetWarehouse))]
    [RequirePermission(Permission.ReadCatalog)]
    public async Task<ActionResult<WarehouseDto>> GetWarehouse(Guid id, CancellationToken ct) =>
        await warehouses.GetAsync(id, ct) is { } warehouse ? warehouse : NotFound();

    [HttpPost]
    [RequirePermission(Permission.ManageCatalog)]
    public async Task<IActionResult> Create(SaveWarehouseRequest request, CancellationToken ct) =>
        await warehouses.CreateAsync(ToCommand(request), ct) switch
        {
            SaveResult<WarehouseDto>.Saved saved => CreatedAtRoute(nameof(GetWarehouse), new { id = saved.Value.Id }, saved.Value),
            _ => DuplicateCode(),
        };

    [HttpPut("{id:guid}")]
    [RequirePermission(Permission.ManageCatalog)]
    public async Task<IActionResult> Update(Guid id, SaveWarehouseRequest request, CancellationToken ct) =>
        await warehouses.UpdateAsync(id, ToCommand(request), ct) switch
        {
            SaveResult<WarehouseDto>.Saved saved => Ok(saved.Value),
            SaveResult<WarehouseDto>.NotFound => NotFound(),
            _ => DuplicateCode(),
        };

    private static SaveWarehouse ToCommand(SaveWarehouseRequest request) => new(request.Code, request.Name, request.IsActive);

    private ObjectResult DuplicateCode() => Problem(
        statusCode: StatusCodes.Status409Conflict,
        title: "Warehouse code already used",
        detail: "Another warehouse in this company has the same code.");
}

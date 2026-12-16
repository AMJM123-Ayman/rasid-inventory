using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Rasid.Application.Common;
using Rasid.Application.Items;
using Rasid.Application.Security;
using Rasid.Domain.Items;
using Rasid.Web.Infrastructure;

namespace Rasid.Web.Api.Items;

public sealed record SaveItemRequest(
    [Required, StringLength(Item.SkuMaxLength)] string Sku,
    [Required, StringLength(Item.NameMaxLength)] string NameAr,
    [StringLength(Item.NameMaxLength)] string? NameEn,
    [Required] Unit? Unit,
    [Range(typeof(decimal), "0", "100000000"), MaxDecimals(2)] decimal SalePrice,
    [Range(typeof(decimal), "0", "1000000000"), MaxDecimals(3)] decimal ReorderLevel,
    bool IsActive = true,
    string? Version = null);

[ApiController]
[Route("api/v1/items")]
public sealed class ItemsController(ItemService items) : ControllerBase
{
    [HttpGet]
    [RequirePermission(Permission.ReadCatalog)]
    public Task<PagedResult<ItemDto>> List(string? q, int page = 1, int pageSize = PageRequest.DefaultSize, CancellationToken ct = default) =>
        items.ListAsync(q, new PageRequest(page, pageSize), ct);

    [HttpGet("{id:guid}", Name = nameof(GetItem))]
    [RequirePermission(Permission.ReadCatalog)]
    public async Task<ActionResult<ItemDto>> GetItem(Guid id, CancellationToken ct) =>
        await items.GetAsync(id, ct) is { } item ? item : NotFound();

    [HttpPost]
    [RequirePermission(Permission.ManageCatalog)]
    public async Task<IActionResult> Create(SaveItemRequest request, CancellationToken ct) =>
        await items.CreateAsync(ToDetails(request), ct) switch
        {
            SaveResult<ItemDto>.Saved saved => CreatedAtRoute(nameof(GetItem), new { id = saved.Value.Id }, saved.Value),
            _ => DuplicateSku(),
        };

    [HttpPut("{id:guid}")]
    [RequirePermission(Permission.ManageCatalog)]
    public async Task<IActionResult> Update(Guid id, SaveItemRequest request, CancellationToken ct)
    {
        if (!RowVersion.TryParse(request.Version, out var version))
        {
            ModelState.AddModelError(nameof(request.Version), "Send the version you read, so a newer edit is not overwritten.");
            return ValidationProblem();
        }

        return await items.UpdateAsync(id, ToDetails(request), version, ct) switch
        {
            SaveResult<ItemDto>.Saved saved => Ok(saved.Value),
            SaveResult<ItemDto>.NotFound => NotFound(),
            SaveResult<ItemDto>.Stale => Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "Item changed",
                detail: "Someone saved this item after you opened it. Reload and try again."),
            _ => DuplicateSku(),
        };
    }

    private static ItemDetails ToDetails(SaveItemRequest r) =>
        new(r.Sku, r.NameAr, r.NameEn, r.Unit!.Value, r.SalePrice, r.ReorderLevel, r.IsActive);

    private ObjectResult DuplicateSku() => Problem(
        statusCode: StatusCodes.Status409Conflict,
        title: "SKU already used",
        detail: "Another item in this company has the same SKU.");
}

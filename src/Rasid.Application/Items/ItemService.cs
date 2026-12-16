using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Rasid.Application.Abstractions;
using Rasid.Application.Common;
using Rasid.Domain.Items;

namespace Rasid.Application.Items;

public sealed record ItemDto(
    Guid Id, string Sku, string NameAr, string? NameEn, Unit Unit, decimal SalePrice, decimal ReorderLevel, bool IsActive, string Version);

public sealed class ItemService(IRasidDb db)
{
    public const int SearchMaxLength = 100;

    private static readonly Expression<Func<Item, ItemDto>> ToDto = i =>
        new ItemDto(i.Id, i.Sku, i.NameAr, i.NameEn, i.Unit, i.SalePrice, i.ReorderLevel, i.IsActive, Convert.ToBase64String(i.Version));

    private static readonly Func<Item, ItemDto> ToDtoInMemory = ToDto.Compile();

    /// <summary>Search matches the SKU or either name, anywhere in the text.</summary>
    public async Task<PagedResult<ItemDto>> ListAsync(string? search, PageRequest page, CancellationToken ct)
    {
        var query = db.Items.AsNoTracking();
        if (Normalize(search) is { } q)
        {
            query = query.Where(i => i.Sku.Contains(q) || i.NameAr.Contains(q) || (i.NameEn != null && i.NameEn.Contains(q)));
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderBy(i => i.Sku).ThenBy(i => i.Id)
            .Skip(page.Skip).Take(page.PageSize)
            .Select(ToDto)
            .ToListAsync(ct);

        return new PagedResult<ItemDto>(items, total, page.Page, page.PageSize);
    }

    public Task<ItemDto?> GetAsync(Guid id, CancellationToken ct) =>
        db.Items.AsNoTracking().Where(i => i.Id == id).Select(ToDto).SingleOrDefaultAsync(ct);

    public async Task<SaveResult<ItemDto>> CreateAsync(ItemDetails details, CancellationToken ct)
    {
        var item = Item.Create(details);
        db.Items.Add(item);
        return await SaveAsync(item, ct);
    }

    public async Task<SaveResult<ItemDto>> UpdateAsync(Guid id, ItemDetails details, byte[] version, CancellationToken ct)
    {
        var item = await db.Items.SingleOrDefaultAsync(i => i.Id == id, ct);
        if (item is null)
        {
            return new SaveResult<ItemDto>.NotFound();
        }

        if (!item.Version.AsSpan().SequenceEqual(version))
        {
            return new SaveResult<ItemDto>.Stale();
        }

        item.Update(details);
        return await SaveAsync(item, ct);
    }

    internal static string? Normalize(string? search)
    {
        var trimmed = search?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed[..Math.Min(trimmed.Length, SearchMaxLength)];
    }

    private async Task<SaveResult<ItemDto>> SaveAsync(Item item, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (UniqueConstraintException)
        {
            return new SaveResult<ItemDto>.Duplicate();
        }
        catch (DbUpdateConcurrencyException)
        {
            return new SaveResult<ItemDto>.Stale();
        }

        return new SaveResult<ItemDto>.Saved(ToDtoInMemory(item));
    }
}

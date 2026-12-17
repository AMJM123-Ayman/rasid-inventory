using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Rasid.Application.Abstractions;
using Rasid.Application.Common;
using Rasid.Application.Items;
using Rasid.Domain.Customers;

namespace Rasid.Application.Customers;

public sealed record CustomerDto(Guid Id, string Name, string? Phone, string? TaxNumber, bool IsActive, string Version);

public sealed record CustomerDetails(string Name, string? Phone, string? TaxNumber, bool IsActive);

public sealed class CustomerService(IRasidDb db)
{
    private static readonly Expression<Func<Customer, CustomerDto>> ToDto = c =>
        new CustomerDto(c.Id, c.Name, c.Phone, c.TaxNumber, c.IsActive, Convert.ToBase64String(c.Version));

    private static readonly Func<Customer, CustomerDto> ToDtoInMemory = ToDto.Compile();

    /// <summary>Search matches the name or the phone, anywhere in the text.</summary>
    public async Task<PagedResult<CustomerDto>> ListAsync(string? search, PageRequest page, CancellationToken ct)
    {
        var query = db.Customers.AsNoTracking();
        if (ItemService.Normalize(search) is { } q)
        {
            query = query.Where(c => c.Name.Contains(q) || (c.Phone != null && c.Phone.Contains(q)));
        }

        var total = await query.CountAsync(ct);
        var customers = await query
            .OrderBy(c => c.Name).ThenBy(c => c.Id)
            .Skip(page.Skip).Take(page.PageSize)
            .Select(ToDto)
            .ToListAsync(ct);

        return new PagedResult<CustomerDto>(customers, total, page.Page, page.PageSize);
    }

    public Task<CustomerDto?> GetAsync(Guid id, CancellationToken ct) =>
        db.Customers.AsNoTracking().Where(c => c.Id == id).Select(ToDto).SingleOrDefaultAsync(ct);

    public async Task<SaveResult<CustomerDto>> CreateAsync(CustomerDetails details, CancellationToken ct)
    {
        var customer = Customer.Create(details.Name, details.Phone, details.TaxNumber, details.IsActive);
        db.Customers.Add(customer);
        return await SaveAsync(customer, ct);
    }

    public async Task<SaveResult<CustomerDto>> UpdateAsync(Guid id, CustomerDetails details, byte[] version, CancellationToken ct)
    {
        var customer = await db.Customers.SingleOrDefaultAsync(c => c.Id == id, ct);
        if (customer is null)
        {
            return new SaveResult<CustomerDto>.NotFound();
        }

        if (!customer.Version.AsSpan().SequenceEqual(version))
        {
            return new SaveResult<CustomerDto>.Stale();
        }

        customer.Update(details.Name, details.Phone, details.TaxNumber, details.IsActive);
        return await SaveAsync(customer, ct);
    }

    private async Task<SaveResult<CustomerDto>> SaveAsync(Customer customer, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return new SaveResult<CustomerDto>.Stale();
        }

        return new SaveResult<CustomerDto>.Saved(ToDtoInMemory(customer));
    }
}

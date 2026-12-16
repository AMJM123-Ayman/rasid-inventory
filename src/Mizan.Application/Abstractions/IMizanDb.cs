namespace Mizan.Application.Abstractions;

/// <summary>
/// What use cases see of the database. EF Core's DbSet already is the repository, so this only
/// narrows the context to the sets the application works with.
/// </summary>
public interface IMizanDb
{
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Mizan.Application.Abstractions;
using Mizan.Infrastructure.Identity;

namespace Mizan.Infrastructure.Persistence;

public sealed class MizanDbContext(DbContextOptions<MizanDbContext> options)
    : IdentityUserContext<AppUser, Guid>(options), IMizanDb
{
    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(MizanDbContext).Assembly);
    }
}

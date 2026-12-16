using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Mizan.Application.Abstractions;
using Mizan.Infrastructure.Persistence;

namespace Mizan.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("ConnectionStrings:Default is not set.");

        services.AddDbContext<MizanDbContext>(options => options.UseSqlServer(connectionString));
        services.AddScoped<IMizanDb>(sp => sp.GetRequiredService<MizanDbContext>());

        services.AddHealthChecks().AddDbContextCheck<MizanDbContext>("database");

        return services;
    }
}

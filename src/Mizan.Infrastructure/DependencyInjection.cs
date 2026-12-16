using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Mizan.Application.Abstractions;
using Mizan.Infrastructure.Persistence;
using Mizan.Infrastructure.Tenancy;

namespace Mizan.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("ConnectionStrings:Default is not set.");

        services.AddScoped<TenantIsolationInterceptor>();
        services.AddDbContext<MizanDbContext>((sp, options) => options
            .UseSqlServer(connectionString)
            .AddInterceptors(sp.GetRequiredService<TenantIsolationInterceptor>()));
        services.AddScoped<IMizanDb>(sp => sp.GetRequiredService<MizanDbContext>());

        services.AddHealthChecks().AddDbContextCheck<MizanDbContext>("database");

        return services;
    }
}

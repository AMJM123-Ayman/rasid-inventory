using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Rasid.Application.Abstractions;
using Rasid.Infrastructure.Audit;
using Rasid.Infrastructure.Identity;
using Rasid.Infrastructure.Invoices;
using Rasid.Infrastructure.Pdf;
using Rasid.Infrastructure.Persistence;
using Rasid.Infrastructure.Reports;
using Rasid.Infrastructure.Stock;
using Rasid.Infrastructure.Tenancy;

namespace Rasid.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("ConnectionStrings:Default is not set.");

        services.AddScoped<TenantIsolationInterceptor>();
        services.AddScoped<AuditInterceptor>();
        // Audit first, so the rows it adds go through the same company check as everything else.
        services.AddDbContext<RasidDbContext>((sp, options) => options
            .UseSqlServer(connectionString)
            .AddInterceptors(sp.GetRequiredService<AuditInterceptor>(), sp.GetRequiredService<TenantIsolationInterceptor>()));
        services.AddScoped<IRasidDb>(sp => sp.GetRequiredService<RasidDbContext>());

        services.AddHealthChecks().AddDbContextCheck<RasidDbContext>("database");

        services.AddSingleton<ShiftableClock>();
        services.AddSingleton<TimeProvider>(sp => sp.GetRequiredService<ShiftableClock>());
        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.Section))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddScoped<TokenService>();
        services.AddScoped<AccountService>();
        services.AddScoped<StockService>();
        services.AddScoped<InvoicePosting>();
        services.AddScoped<AuditQueries>();
        services.AddScoped<TeamService>();
        services.AddScoped<Demo.DemoCompany>();
        PdfSetup.Run();
        services.AddSingleton<DailySummaryWorker>();
        // Tests turn the timer off and call RunOnceAsync themselves, so a run never lands in the middle of a test.
        if (configuration.GetValue("Reports:DailySummaryJob", defaultValue: true))
        {
            services.AddHostedService(sp => sp.GetRequiredService<DailySummaryWorker>());
        }
        services.AddScoped<InvitationService>();

        services.AddIdentityCore<AppUser>(options =>
            {
                options.User.RequireUniqueEmail = true;
                options.Password.RequiredLength = 8;
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddEntityFrameworkStores<RasidDbContext>();

        return services;
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Rasid.Application.Abstractions;
using Rasid.Application.Dashboard;
using Rasid.Infrastructure.Persistence;

namespace Rasid.Infrastructure.Reports;

/// <summary>
/// Writes each company's daily summary rows. Runs at start-up and then every 30 minutes rather than once at
/// midnight: companies sit in different time zones, and a server that was down at midnight catches up on its own.
/// </summary>
public sealed partial class DailySummaryWorker(IServiceScopeFactory scopes, ILogger<DailySummaryWorker> log) : BackgroundService
{
    public static readonly TimeSpan Every = TimeSpan.FromMinutes(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Every);
        do
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // One bad night must not stop the job for good; the next run tries again.
                LogRunFailed(ex);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public async Task<int> RunOnceAsync(CancellationToken ct)
    {
        List<Guid> companies;
        using (var scope = scopes.CreateScope())
        {
            companies = await scope.ServiceProvider.GetRequiredService<RasidDbContext>().Tenants.AsNoTracking().Select(t => t.Id).ToListAsync(ct);
        }

        var written = 0;
        foreach (var companyId in companies)
        {
            // A scope per company: its own DbContext, and the company filter and save guard set to that company only.
            using var scope = scopes.CreateScope();
            using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(companyId);
            try
            {
                written += await scope.ServiceProvider.GetRequiredService<DailySummaryWriter>().WriteMissingAsync(ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogCompanyFailed(ex, companyId);
            }
        }

        return written;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Daily summary run failed")]
    private partial void LogRunFailed(Exception ex);

    [LoggerMessage(Level = LogLevel.Error, Message = "Daily summary failed for company {CompanyId}")]
    private partial void LogCompanyFailed(Exception ex, Guid companyId);
}

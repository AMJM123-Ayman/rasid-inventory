using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Rasid.Infrastructure.Persistence;
using Testcontainers.MsSql;
using Xunit;

namespace Rasid.IntegrationTests.Infrastructure;

/// <summary>
/// Runs the real host against SQL Server in a container. Starting the container takes several
/// seconds, so every test class in the "Api" collection shares one.
/// </summary>
public sealed class RasidApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly MsSqlContainer _sql = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();

    public string ConnectionString => _sql.GetConnectionString();

    public async ValueTask InitializeAsync()
    {
        await _sql.StartAsync();

        await using var scope = Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<RasidDbContext>().Database.MigrateAsync();
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await _sql.DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        // UseSetting is visible to Program.cs before it reads configuration; later sources are not.
        builder.UseSetting("ConnectionStrings:Default", _sql.GetConnectionString());
        // Every test calls from the same address, so per-IP limits would trip across tests.
        builder.UseSetting("RateLimits:AuthPermitLimit", "10000");
        builder.UseSetting("Reports:DailySummaryJob", "false");
        builder.UseSetting("Jwt:SigningKey", "integration-tests-signing-key-0123456789abcdef");
    }
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<RasidApiFactory>
{
    public const string Name = "Api";
}

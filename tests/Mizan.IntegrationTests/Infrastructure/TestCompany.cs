using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Mizan.Domain.Tenancy;
using Mizan.Infrastructure.Identity;
using Mizan.Infrastructure.Persistence;

namespace Mizan.IntegrationTests.Infrastructure;

/// <summary>A freshly signed-up company with its Owner signed in.</summary>
internal sealed class TestCompany
{
    public const string Password = "Store-Keeper-9";

    private TestCompany(MizanApiFactory factory, HttpClient owner, Guid tenantId)
    {
        Factory = factory;
        Owner = owner;
        TenantId = tenantId;
    }

    public MizanApiFactory Factory { get; }
    public HttpClient Owner { get; }
    public Guid TenantId { get; }

    public static async Task<TestCompany> CreateAsync(MizanApiFactory factory, Country country = Country.Egypt)
    {
        var owner = factory.CreateClient();
        var response = await owner.PostJsonAsync("/api/v1/auth/signup", new
        {
            companyName = "Test Trading Co",
            country,
            email = Http.NewEmail(),
            password = Password,
            language = "en",
        });
        response.EnsureSuccessStatusCode();
        owner.UseToken((await response.ReadAsync<TokenBody>()).AccessToken);

        var me = await (await owner.GetPathAsync("/api/v1/auth/me")).ReadAsync<MeBody>();
        return new TestCompany(factory, owner, me.TenantId);
    }

    /// <summary>Adds a signed-in user with the given role straight through the database.</summary>
    public async Task<HttpClient> AddUserAsync(Role role)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var db = scope.ServiceProvider.GetRequiredService<MizanDbContext>();
        var email = Http.NewEmail();
        var user = new AppUser { Id = Guid.CreateVersion7(), UserName = email, Email = email };
        var created = await users.CreateAsync(user, Password);
        if (!created.Succeeded)
        {
            throw new InvalidOperationException(string.Join(", ", created.Errors.Select(e => e.Description)));
        }

        db.Memberships.Add(new TenantMembership(TenantId, user.Id, role));
        await db.SaveChangesAsync();

        var client = Factory.CreateClient();
        client.UseToken(scope.ServiceProvider.GetRequiredService<TokenService>().Issue(user.Id, TenantId, role).Value);
        return client;
    }
}

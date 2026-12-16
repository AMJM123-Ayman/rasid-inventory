using Mizan.Domain.Tenancy;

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
}

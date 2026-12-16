using Microsoft.AspNetCore.Mvc.Testing;
using Mizan.Domain.Tenancy;

namespace Mizan.IntegrationTests.Infrastructure;

/// <summary>A freshly signed-up company with its Owner signed in.</summary>
internal sealed class TestCompany
{
    public const string Password = "Store-Keeper-9";

    private TestCompany(WebApplicationFactory<Program> factory, HttpClient owner, Guid tenantId)
    {
        Factory = factory;
        Owner = owner;
        TenantId = tenantId;
    }

    public WebApplicationFactory<Program> Factory { get; }
    public HttpClient Owner { get; }
    public Guid TenantId { get; }

    public static async Task<TestCompany> CreateAsync(WebApplicationFactory<Program> factory, Country country = Country.Egypt)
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

    /// <summary>Invites a user with the given role, accepts the invitation and returns them signed in.</summary>
    public async Task<HttpClient> AddUserAsync(Role role)
    {
        var invited = await Owner.PostJsonAsync("/api/v1/invitations", new { email = Http.NewEmail(), role });
        invited.EnsureSuccessStatusCode();
        var url = (await invited.ReadAsync<InvitationBody>()).AcceptUrl;
        var token = url[(url.IndexOf("token=", StringComparison.Ordinal) + "token=".Length)..];

        var client = Factory.CreateClient();
        var accepted = await client.PostJsonAsync("/api/v1/invitations/accept", new { token, password = Password });
        accepted.EnsureSuccessStatusCode();
        client.UseToken((await accepted.ReadAsync<TokenBody>()).AccessToken);
        return client;
    }

    private sealed record InvitationBody(string AcceptUrl, DateTimeOffset ExpiresAtUtc);
}

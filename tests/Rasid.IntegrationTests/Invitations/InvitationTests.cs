using System.Net;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Rasid.Domain.Tenancy;
using Rasid.Infrastructure.Persistence;
using Rasid.IntegrationTests.Infrastructure;
using Xunit;

namespace Rasid.IntegrationTests.Invitations;

[Collection(ApiCollection.Name)]
public sealed class InvitationTests(RasidApiFactory factory)
{
    private const string Invite = "/api/v1/invitations";
    private const string Accept = "/api/v1/invitations/accept";

    [Fact]
    public async Task Owner_invites_accountant_who_accepts()
    {
        var company = await TestCompany.CreateAsync(factory);
        var token = await InviteAsync(company.Owner, Http.NewEmail(), "Accountant");
        using var anonymous = factory.CreateClient();

        var accepted = await anonymous.PostJsonAsync(Accept, new { token, password = TestCompany.Password });

        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        anonymous.UseToken((await accepted.ReadAsync<TokenBody>()).AccessToken);
        var me = await (await anonymous.GetPathAsync("/api/v1/auth/me")).ReadAsync<MeBody>();
        Assert.Equal(company.TenantId, me.TenantId);
        Assert.Equal("Accountant", me.Role);
    }

    [Fact]
    public async Task Storekeeper_cannot_invite()
    {
        var company = await TestCompany.CreateAsync(factory);
        using var storekeeper = await company.AddUserAsync(Role.Storekeeper);

        var response = await storekeeper.PostJsonAsync(Invite, new { email = Http.NewEmail(), role = "Accountant" });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Owner_role_cannot_be_invited()
    {
        var company = await TestCompany.CreateAsync(factory);

        var response = await company.Owner.PostJsonAsync(Invite, new { email = Http.NewEmail(), role = "Owner" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Token_cannot_be_used_twice()
    {
        var company = await TestCompany.CreateAsync(factory);
        var token = await InviteAsync(company.Owner, Http.NewEmail(), "Storekeeper");
        using var client = factory.CreateClient();
        await client.PostJsonAsync(Accept, new { token, password = TestCompany.Password });

        var again = await client.PostJsonAsync(Accept, new { token, password = TestCompany.Password });

        Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);
    }

    [Fact]
    public async Task Made_up_token_is_rejected_with_the_same_message()
    {
        var company = await TestCompany.CreateAsync(factory);
        var token = await InviteAsync(company.Owner, Http.NewEmail(), "Storekeeper");
        using var client = factory.CreateClient();
        await client.PostJsonAsync(Accept, new { token, password = TestCompany.Password });

        var used = await (await client.PostJsonAsync(Accept, new { token, password = TestCompany.Password })).ReadAsync<ProblemBody>();
        var madeUp = await client.PostJsonAsync(Accept, new { token = "not-a-real-token", password = TestCompany.Password });

        Assert.Equal(HttpStatusCode.BadRequest, madeUp.StatusCode);
        Assert.Equal(used.Detail, (await madeUp.ReadAsync<ProblemBody>()).Detail);
    }

    [Fact]
    public async Task Expired_token_is_rejected()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        await using var timed = factory.WithWebHostBuilder(b =>
            b.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(clock)));
        var company = await TestCompany.CreateAsync(timed);
        var token = await InviteAsync(company.Owner, Http.NewEmail(), "Accountant");

        clock.Advance(TimeSpan.FromDays(8));
        using var client = timed.CreateClient();
        var response = await client.PostJsonAsync(Accept, new { token, password = TestCompany.Password });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Invite_for_email_registered_elsewhere_is_409_and_keeps_membership()
    {
        var (a, b) = (await TestCompany.CreateAsync(factory), await TestCompany.CreateAsync(factory));
        var email = Http.NewEmail();
        // Both invitations go out before the account exists; inviting afterwards is already refused at invite time.
        var joinB = await InviteAsync(b.Owner, email, "Storekeeper");
        var joinA = await InviteAsync(a.Owner, email, "Accountant");
        using var client = factory.CreateClient();
        await client.PostJsonAsync(Accept, new { token = joinB, password = TestCompany.Password });

        var response = await client.PostJsonAsync(Accept, new { token = joinA, password = TestCompany.Password });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RasidDbContext>();
        var normalized = email.ToUpperInvariant();
        var userId = await db.Users.Where(u => u.NormalizedEmail == normalized).Select(u => u.Id).SingleAsync(TestContext.Current.CancellationToken);
        var membership = await db.Memberships.SingleAsync(m => m.UserId == userId, TestContext.Current.CancellationToken);
        Assert.Equal(b.TenantId, membership.TenantId);
        Assert.Equal(Role.Storekeeper, membership.Role);
    }

    [Fact]
    public async Task Only_the_hash_is_stored()
    {
        var company = await TestCompany.CreateAsync(factory);
        var token = await InviteAsync(company.Owner, Http.NewEmail(), "Accountant");

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RasidDbContext>();
        var stored = await db.Invitations.IgnoreQueryFilters()
            .Where(i => i.TenantId == company.TenantId)
            .Select(i => i.TokenHash)
            .SingleAsync(TestContext.Current.CancellationToken);

        Assert.NotEqual(token, stored);
        Assert.DoesNotContain(token, stored, StringComparison.Ordinal);
    }

    private static async Task<string> InviteAsync(HttpClient owner, string email, string role)
    {
        var response = await owner.PostJsonAsync(Invite, new { email, role });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var url = (await response.ReadAsync<InvitationBody>()).AcceptUrl;
        return url[(url.IndexOf("token=", StringComparison.Ordinal) + "token=".Length)..];
    }

    private sealed record InvitationBody(string AcceptUrl, DateTimeOffset ExpiresAtUtc);
}

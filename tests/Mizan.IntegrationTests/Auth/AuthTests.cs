using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Mizan.Infrastructure.Persistence;
using Mizan.IntegrationTests.Infrastructure;
using Xunit;

namespace Mizan.IntegrationTests.Auth;

[Collection(ApiCollection.Name)]
public sealed class AuthTests(MizanApiFactory factory)
{
    private static object SignUp(string email, string password = TestCompany.Password, string companyName = "Delta Parts") => new
    {
        companyName,
        country = "Egypt",
        email,
        password,
        language = "ar",
    };

    [Fact]
    public async Task Sign_up_returns_token_for_the_new_company()
    {
        using var client = factory.CreateClient();

        var response = await client.PostJsonAsync("/api/v1/auth/signup", SignUp(Http.NewEmail()));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var claims = Claims((await response.ReadAsync<TokenBody>()).AccessToken);
        Assert.Equal("Owner", claims.GetProperty("role").GetString());

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MizanDbContext>();
        var tenantId = Guid.Parse(claims.GetProperty("tid").GetString()!);
        var tenant = await db.Tenants.SingleAsync(t => t.Id == tenantId, TestContext.Current.CancellationToken);
        Assert.Equal("Delta Parts", tenant.Name);
        Assert.Equal("EGP", tenant.Currency);
    }

    [Fact]
    public async Task Sign_in_with_correct_password_returns_token()
    {
        using var client = factory.CreateClient();
        var email = Http.NewEmail();
        await client.PostJsonAsync("/api/v1/auth/signup", SignUp(email));

        var response = await client.PostJsonAsync("/api/v1/auth/token", new { email, password = TestCompany.Password });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(string.IsNullOrEmpty((await response.ReadAsync<TokenBody>()).AccessToken));
    }

    [Fact]
    public async Task Wrong_password_returns_401_problem()
    {
        using var client = factory.CreateClient();
        var email = Http.NewEmail();
        await client.PostJsonAsync("/api/v1/auth/signup", SignUp(email));

        var response = await client.PostJsonAsync("/api/v1/auth/token", new { email, password = "Wrong-pass-1" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Unknown_email_returns_the_same_401_as_wrong_password()
    {
        using var client = factory.CreateClient();
        var email = Http.NewEmail();
        await client.PostJsonAsync("/api/v1/auth/signup", SignUp(email));

        var wrongPassword = await (await client.PostJsonAsync("/api/v1/auth/token", new { email, password = "Wrong-pass-1" })).ReadAsync<ProblemBody>();
        var unknownEmail = await (await client.PostJsonAsync("/api/v1/auth/token", new { email = Http.NewEmail(), password = "Wrong-pass-1" })).ReadAsync<ProblemBody>();

        Assert.Equal(wrongPassword.Title, unknownEmail.Title);
        Assert.Equal(wrongPassword.Detail, unknownEmail.Detail);
    }

    [Fact]
    public async Task Email_differing_in_case_and_spaces_is_taken()
    {
        using var client = factory.CreateClient();
        var local = $"owner-{Guid.NewGuid():N}";
        await client.PostJsonAsync("/api/v1/auth/signup", SignUp($"{local}@example.com"));

        var response = await client.PostJsonAsync("/api/v1/auth/signup", SignUp($"  {local.ToUpperInvariant()}@Example.COM "));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MizanDbContext>();
        var normalized = $"{local}@example.com".ToUpperInvariant();
        Assert.Equal(1, await db.Users.CountAsync(u => u.NormalizedEmail == normalized, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Me_returns_the_callers_company()
    {
        var company = await TestCompany.CreateAsync(factory);

        var me = await (await company.Owner.GetPathAsync("/api/v1/auth/me")).ReadAsync<MeBody>();

        Assert.Equal(company.TenantId, me.TenantId);
        Assert.Equal("Owner", me.Role);
    }

    [Fact]
    public async Task Not_signed_in_is_401()
    {
        using var client = factory.CreateClient();

        var response = await client.GetPathAsync("/api/v1/auth/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Tampered_token_is_rejected()
    {
        using var client = factory.CreateClient();
        var token = (await (await client.PostJsonAsync("/api/v1/auth/signup", SignUp(Http.NewEmail()))).ReadAsync<TokenBody>()).AccessToken;
        // Change the first signature character: the last one partly encodes padding bits and may decode the same.
        var at = token.LastIndexOf('.') + 1;
        client.UseToken(token[..at] + (token[at] == 'A' ? 'B' : 'A') + token[(at + 1)..]);

        var response = await client.GetPathAsync("/api/v1/auth/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Too_many_sign_in_attempts_return_429()
    {
        await using var limited = factory.WithWebHostBuilder(b => b.UseSetting("RateLimits:AuthPermitLimit", "3"));
        using var client = limited.CreateClient();
        var body = new { email = Http.NewEmail(), password = "Wrong-pass-1" };

        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostJsonAsync("/api/v1/auth/token", body)).StatusCode);
        }

        var blocked = await client.PostJsonAsync("/api/v1/auth/token", body);

        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
        Assert.NotNull(blocked.Headers.RetryAfter);
    }

    [Fact]
    public async Task Invalid_sign_up_returns_400_with_field_errors()
    {
        using var client = factory.CreateClient();

        var response = await client.PostJsonAsync("/api/v1/auth/signup", SignUp(Http.NewEmail(), password: "short", companyName: ""));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.ReadAsync<ProblemBody>();
        Assert.NotNull(problem.Errors);
        Assert.Contains(problem.Errors.Keys, k => k.Equals("companyName", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Weak_password_returns_400_on_the_password_field()
    {
        using var client = factory.CreateClient();

        var response = await client.PostJsonAsync("/api/v1/auth/signup", SignUp(Http.NewEmail(), password: "alllowercase"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.ReadAsync<ProblemBody>();
        Assert.Contains(problem.Errors!.Keys, k => k.Equals("password", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Account_locks_after_five_wrong_passwords_even_for_the_right_one()
    {
        using var client = factory.CreateClient();
        var email = Http.NewEmail();
        await client.PostJsonAsync("/api/v1/auth/signup", SignUp(email));
        for (var i = 0; i < 5; i++)
        {
            await client.PostJsonAsync("/api/v1/auth/token", new { email, password = "Wrong-pass-1" });
        }

        var response = await client.PostJsonAsync("/api/v1/auth/token", new { email, password = TestCompany.Password });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public void App_refuses_to_start_with_a_short_signing_key()
    {
        using var weak = factory.WithWebHostBuilder(b => b.UseSetting("Jwt:SigningKey", "change-me"));

        var error = Assert.ThrowsAny<Exception>(() => weak.CreateClient());

        Assert.Contains("SigningKey", error.ToString(), StringComparison.Ordinal);
    }

    private static JsonElement Claims(string jwt)
    {
        var payload = jwt.Split('.')[1].Replace('-', '+').Replace('_', '/');
        payload = payload.PadRight(payload.Length + ((4 - (payload.Length % 4)) % 4), '=');
        return JsonElement.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(payload)));
    }
}

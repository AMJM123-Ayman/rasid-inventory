using System.Net;
using Mizan.IntegrationTests.Infrastructure;
using Xunit;

namespace Mizan.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class HostingTests(MizanApiFactory factory)
{
    private static readonly Uri Health = new("/health", UriKind.Relative);

    [Fact]
    public async Task Health_reports_healthy_when_database_is_up()
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync(Health, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Responses_carry_a_correlation_id()
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync(Health, TestContext.Current.CancellationToken);

        Assert.False(string.IsNullOrWhiteSpace(response.Headers.GetValues("X-Correlation-Id").Single()));
    }

    [Fact]
    public async Task A_plain_correlation_id_from_the_caller_is_echoed()
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, Health);
        request.Headers.Add("X-Correlation-Id", "abc");

        var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal("abc", response.Headers.GetValues("X-Correlation-Id").Single());
    }

    [Fact]
    public async Task A_correlation_id_with_line_breaks_is_replaced()
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, Health);
        request.Headers.TryAddWithoutValidation("X-Correlation-Id", "abc%0Afake log line");

        var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.NotEqual("abc%0Afake log line", response.Headers.GetValues("X-Correlation-Id").Single());
    }
}

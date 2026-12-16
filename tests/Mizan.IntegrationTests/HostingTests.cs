using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Mizan.IntegrationTests;

public sealed class HostingTests
{
    [Fact]
    public async Task Health_endpoint_returns_200()
    {
        await using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();

        var response = await client.GetAsync(new Uri("/health", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}

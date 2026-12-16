using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Xunit;

namespace Mizan.IntegrationTests.Infrastructure;

internal static class Http
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static Task<HttpResponseMessage> PostJsonAsync(this HttpClient client, string url, object body) =>
        client.PostAsJsonAsync(new Uri(url, UriKind.Relative), body, Json, Ct);

    public static Task<HttpResponseMessage> PutJsonAsync(this HttpClient client, string url, object body) =>
        client.PutAsJsonAsync(new Uri(url, UriKind.Relative), body, Json, Ct);

    public static Task<HttpResponseMessage> GetPathAsync(this HttpClient client, string url) =>
        client.GetAsync(new Uri(url, UriKind.Relative), Ct);

    public static async Task<T> ReadAsync<T>(this HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<T>(Json, Ct)
        ?? throw new InvalidOperationException("Empty response body.");

    public static void UseToken(this HttpClient client, string token) =>
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

    public static string NewEmail() => $"user-{Guid.NewGuid():N}@example.com";
}

internal sealed record TokenBody(string AccessToken, DateTimeOffset ExpiresAtUtc);

internal sealed record MeBody(Guid UserId, Guid TenantId, string Role);

internal sealed record ProblemBody(string? Title, string? Detail, int? Status, Dictionary<string, string[]>? Errors);

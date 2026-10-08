using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TruckTracker.Tests.Infrastructure;

public static class Json
{
    // same settings as the API: camelCase, enums as strings
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };
}

public static class HttpExtensions
{
    public static Task<HttpResponseMessage> PostJsonAsync<T>(this HttpClient client, string url, T body) =>
        client.PostAsJsonAsync(url, body, Json.Options);

    public static Task<HttpResponseMessage> PutJsonAsync<T>(this HttpClient client, string url, T body) =>
        client.PutAsJsonAsync(url, body, Json.Options);

    public static async Task<T> ReadAsync<T>(this HttpResponseMessage response)
    {
        var value = await response.Content.ReadFromJsonAsync<T>(Json.Options);
        return value ?? throw new InvalidOperationException($"The response body was empty, expected {typeof(T).Name}.");
    }

    // fails with the response body in the message, which makes a wrong status easy to understand
    public static async Task ShouldBe(this HttpResponseMessage response, HttpStatusCode expected, string? what = null)
    {
        if (response.StatusCode == expected)
            return;

        var body = await response.Content.ReadAsStringAsync();
        var request = response.RequestMessage;
        Assert.Fail(
            $"{what ?? $"{request?.Method} {request?.RequestUri?.PathAndQuery}"}: " +
            $"expected {(int)expected} {expected}, got {(int)response.StatusCode} {response.StatusCode}. Body: {body}");
    }
}

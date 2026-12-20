using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace LunarNav.Tests;

/// <summary>Behind Render, as in the Dockerfile (ASPNETCORE_FORWARDEDHEADERS_ENABLED=true): the rate limit must key on the
/// IP the proxy appends, not on whatever the client wrote first in X-Forwarded-For.</summary>
public class ProxyHeaderTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient _client = factory.WithWebHostBuilder(b => b
        .UseSetting("DataDir", ApiTests.FindDataDir())
        .UseSetting("DemPath", "no-such-file.img")
        .UseSetting("FORWARDEDHEADERS_ENABLED", "true")).CreateClient();

    [Fact]
    public async Task RateLimit_IgnoresSpoofedForwardedFor()
    {
        HttpStatusCode last = 0;
        for (var i = 0; i <= 300; i++)   // limit is 300 per minute per IP
        {
            var req = new HttpRequestMessage(HttpMethod.Get, "/api/about"); // /api/health is exempt from the limit
            req.Headers.Add("X-Forwarded-For", $"10.0.{i / 256}.{i % 256}, 203.0.113.7"); // spoofed, then the proxy's
            last = (await _client.SendAsync(req)).StatusCode;
        }
        Assert.Equal(HttpStatusCode.TooManyRequests, last);
    }

    [Fact]
    public async Task Health_IsNotRateLimited()
    {
        for (var i = 0; i <= 300; i++)   // one past the per-ip limit, all from one client IP
        {
            var req = new HttpRequestMessage(HttpMethod.Get, "/api/health");
            req.Headers.Add("X-Forwarded-For", "203.0.113.8");
            Assert.Equal(HttpStatusCode.OK, (await _client.SendAsync(req)).StatusCode);
        }
    }

    [Fact]
    public async Task OpenApi_ServerUrl_IsHttpsBehindProxy()
    {
        var req = new HttpRequestMessage(HttpMethod.Get, "/openapi/v1.json");
        req.Headers.Add("X-Forwarded-Proto", "https");
        req.Headers.Add("X-Forwarded-For", "198.51.100.9");
        var json = await (await _client.SendAsync(req)).Content.ReadAsStringAsync();
        Assert.Contains("\"url\": \"https://", json);
    }
}

using System.Net;
using System.Text.Json;
using LectureCompanion.Server.Contracts;
using Microsoft.AspNetCore.Hosting;
using Xunit;

namespace LectureCompanion.Server.Tests;

public sealed class HealthEndpointTests : IClassFixture<ServerTestFactory>
{
    private readonly ServerTestFactory _factory;

    public HealthEndpointTests(ServerTestFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Healthz_reports_ok()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync("/healthz");
        response.EnsureSuccessStatusCode();

        var payload = JsonSerializer.Deserialize<HealthResponse>(
            await response.Content.ReadAsStringAsync(),
            new JsonSerializerOptions(JsonSerializerDefaults.Web));

        Assert.NotNull(payload);
        Assert.Equal("ok", payload.Status);
        Assert.Equal("1", response.Headers.GetValues("X-Protocol-Version").Single());
        Assert.False(string.IsNullOrWhiteSpace(response.Headers.GetValues("X-Request-Id").Single()));
    }

    [Fact]
    public async Task Version_reports_v1()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync("/api/v1/version");
        response.EnsureSuccessStatusCode();

        var payload = JsonSerializer.Deserialize<VersionResponse>(
            await response.Content.ReadAsStringAsync(),
            new JsonSerializerOptions(JsonSerializerDefaults.Web));

        Assert.NotNull(payload);
        Assert.Equal("v1", payload.Api);
    }

    [Fact]
    public async Task Readyz_returns_503_when_database_is_unreachable()
    {
        using var factory = _factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Database:Provider", "postgres");
            builder.UseSetting("Database:AutoMigrate", "false");
            builder.UseSetting(
                "ConnectionStrings:Postgres",
                "Host=127.0.0.1;Port=1;Database=none;Username=none;Timeout=2;Pooling=false");
        });
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/readyz");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("not_ready", body);
        Assert.DoesNotContain("Password", body, StringComparison.OrdinalIgnoreCase);
    }
}

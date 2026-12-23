using System.Net;
using System.Net.Sockets;
using HetsApi.HealthChecks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Xunit;

namespace HetsCommon.Tests;

public class HealthEndpointTests
{
    private static readonly string[] Ready = [HealthCheckDefaults.Ready];

    [Theory]
    [InlineData(HealthStatus.Healthy, HttpStatusCode.OK)]
    [InlineData(HealthStatus.Degraded, HttpStatusCode.ServiceUnavailable)]
    [InlineData(HealthStatus.Unhealthy, HttpStatusCode.ServiceUnavailable)]
    public async Task ReadyFailsWhenAnEssentialDependencyFails(HealthStatus status, HttpStatusCode expected)
    {
        await using var app = await StartAsync(services => services.AddHealthChecks()
            .AddCheck("database", () => new HealthCheckResult(status), Ready));

        using var response = await GetAsync(app, "/health/ready");

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task ReadyIgnoresNonEssentialChecks()
    {
        await using var app = await StartAsync(services => services.AddHealthChecks()
            .AddCheck("background-jobs", () => HealthCheckResult.Unhealthy()));

        using var response = await GetAsync(app, "/health/ready");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task HungDatabaseFailsReadinessButNotLiveness()
    {
        // accepts connections but never answers, like a hung database
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            await using var app = await StartAsync(services => services.AddHetsHealthChecks(
                $"Host=127.0.0.1;Port={port};Database=x;Username=x;Password=x;Timeout=600;CommandTimeout=0;", "https://sso.invalid"));

            var requests = await Task.WhenAll(
                GetAsync(app, "/health/live"),
                GetAsync(app, "/health/ready"),
                GetAsync(app, "/healthz"));

            Assert.Equal(HttpStatusCode.OK, requests[0].StatusCode);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, requests[1].StatusCode);
            Assert.Equal(HttpStatusCode.OK, requests[2].StatusCode);
            Assert.Contains("Unhealthy", await requests[2].Content.ReadAsStringAsync());
        }
        finally
        {
            listener.Stop();
        }
    }

    private static async Task<WebApplication> StartAsync(Action<IServiceCollection> addChecks)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        addChecks(builder.Services);

        var app = builder.Build();
        app.UseHetsHealthChecks();
        await app.StartAsync();
        return app;
    }

    private static async Task<HttpResponseMessage> GetAsync(WebApplication app, string path)
    {
        // the probes give up after 5 seconds
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        return await client.GetAsync(app.Urls.First() + path);
    }
}

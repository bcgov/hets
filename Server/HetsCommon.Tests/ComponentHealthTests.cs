using System.Net;
using HetsApi.HealthChecks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Xunit;

namespace HetsCommon.Tests;

public class ComponentHealthTests
{
    private static readonly string[] Component = { HealthCheckDefaults.Component };
    private static readonly string[] Critical = { HealthCheckDefaults.Component, HealthCheckDefaults.Critical };

    [Theory]
    [InlineData(HealthStatus.Healthy, HealthStatus.Healthy, "operational")]
    [InlineData(HealthStatus.Healthy, HealthStatus.Degraded, "degraded")]
    [InlineData(HealthStatus.Healthy, HealthStatus.Unhealthy, "degraded")]
    [InlineData(HealthStatus.Unhealthy, HealthStatus.Healthy, "outage")]
    public async Task OverallStatus_IsAnOutageOnlyWhenACriticalComponentFails(HealthStatus database, HealthStatus maps, string expected)
    {
        var report = await CreateReporter(checks => checks
            .AddCheck("database", () => new HealthCheckResult(database), Critical)
            .AddCheck("maps", () => new HealthCheckResult(maps), Component)).GetReportAsync(default);

        Assert.Equal(expected, report.Status);
    }

    [Fact]
    public async Task Checks_RunOncePerCacheDuration()
    {
        var runs = 0;
        var time = new ManualTime();
        var reporter = CreateReporter(checks => checks.AddCheck("database", () =>
        {
            Interlocked.Increment(ref runs);
            return HealthCheckResult.Healthy();
        }, Component), time);

        await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => reporter.GetReportAsync(default)));
        Assert.Equal(1, runs);

        time.Now += ComponentHealthReporter.CacheDuration;
        await reporter.GetReportAsync(default);
        Assert.Equal(2, runs);
    }

    [Fact]
    public async Task Endpoint_HidesFailureDetails()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddSingleton<ComponentHealthReporter>();
        builder.Services.AddHealthChecks()
            .AddCheck("database", () => throw new InvalidOperationException("secret-host"), Critical)
            .AddCheck("internal-only", () => HealthCheckResult.Healthy());
        await using var app = builder.Build();
        app.UseHetsHealthChecks();
        await app.StartAsync();

        using var client = new HttpClient();
        using var response = await client.GetAsync(app.Urls.First() + "/health/components");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("""{"name":"database","status":"outage"}""", body);
        Assert.DoesNotContain("secret-host", body);
        Assert.DoesNotContain("internal-only", body);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, """{"issuer":"https://sso.test/realms/a"}""", HealthStatus.Healthy)]
    [InlineData(HttpStatusCode.OK, """{"issuer":"https://sso.test/realms/b"}""", HealthStatus.Unhealthy)]
    [InlineData(HttpStatusCode.OK, """{}""", HealthStatus.Unhealthy)]
    [InlineData(HttpStatusCode.ServiceUnavailable, "", HealthStatus.Unhealthy)]
    public async Task SignIn_RequiresTheConfiguredRealm(HttpStatusCode code, string body, HealthStatus expected)
    {
        var check = new SignInHealthCheck(new StubHttpClientFactory(code, body), "https://sso.test/realms/a/");

        Assert.Equal(expected, (await check.CheckHealthAsync(Context(check))).Status);
    }

    private static ComponentHealthReporter CreateReporter(Action<IHealthChecksBuilder> addChecks, TimeProvider? time = null)
    {
        var services = new ServiceCollection().AddLogging();
        addChecks(services.AddHealthChecks());
        return new ComponentHealthReporter(services.BuildServiceProvider().GetRequiredService<HealthCheckService>(), time);
    }

    private static HealthCheckContext Context(IHealthCheck check) =>
        new() { Registration = new HealthCheckRegistration("check", check, HealthStatus.Unhealthy, null) };

    private sealed class StubHttpClientFactory(HttpStatusCode code, string body) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(new StubHandler(code, body));
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode _code;
        private readonly string _body;

        public StubHandler(HttpStatusCode code, string body) => (_code, _body) = (code, body);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(_code) { Content = new StringContent(_body) });
    }

    private sealed class ManualTime : TimeProvider
    {
        public DateTimeOffset Now = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }
}

using System.Net;
using System.Net.Sockets;
using System.Security.Claims;
using HetsApi.Authentication;
using HetsApi.HealthChecks;
using HetsApi.Observability;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace HetsCommon.Tests;

public class MetricsTests
{
    [Fact]
    public async Task Metrics_ReportDependenciesOnlyOnTheInternalPort()
    {
        var metricsPort = GetFreePort();
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Metrics:Port"] = metricsPort.ToString() });
        builder.Services.AddSingleton<ComponentHealthReporter>();
        builder.Services.AddHealthChecks()
            .AddCheck("metrics-up", () => HealthCheckResult.Healthy(), [HealthCheckDefaults.Component, HealthCheckDefaults.Critical])
            .AddCheck("metrics-partly", () => HealthCheckResult.Degraded(), [HealthCheckDefaults.Component])
            .AddCheck("metrics-down", () => throw new InvalidOperationException("secret-host"), [HealthCheckDefaults.Component]);
        builder.Services.AddHetsMetrics(builder.Configuration);
        await using var app = builder.Build();
        app.UseHetsHealthChecks();
        await app.StartAsync();

        using var client = new HttpClient();
        await client.GetAsync(app.Urls.First() + "/health/components"); // waits for the first check to finish
        var metrics = await client.GetStringAsync($"http://127.0.0.1:{metricsPort}/metrics");
        using var publicResponse = await client.GetAsync(app.Urls.First() + "/metrics");

        Assert.Contains("""app_dependency_status{app="hets",dependency="metrics-up",critical="true"} 1""" + "\n", metrics);
        Assert.Contains("""app_dependency_status{app="hets",dependency="metrics-partly",critical="false"} 0.5""" + "\n", metrics);
        Assert.Contains("""app_dependency_status{app="hets",dependency="metrics-down",critical="false"} 0""" + "\n", metrics);
        Assert.Contains("""app_sign_in_failures_total{app="hets",reason="unknown_user"}""", metrics);
        Assert.DoesNotContain("secret-host", metrics);
        Assert.Equal(HttpStatusCode.NotFound, publicResponse.StatusCode);
    }

    [Fact]
    public void SignInFailures_SeparateBadTokensFromOurOwnErrors()
    {
        Assert.Equal(SignInFailureReasons.ExpiredToken, SignInFailureReasons.FromException(new SecurityTokenExpiredException()));
        Assert.Equal(SignInFailureReasons.InvalidToken, SignInFailureReasons.FromException(new SecurityTokenInvalidSignatureException()));
        Assert.Equal(SignInFailureReasons.InvalidToken, SignInFailureReasons.FromException(new SecurityTokenMalformedException()));
        Assert.Equal(SignInFailureReasons.Error, SignInFailureReasons.FromException(new InvalidOperationException()));
    }

    [Fact]
    public async Task SignInFromAnUnknownDirectory_IsRejected()
    {
        var context = new TokenValidatedContext(new DefaultHttpContext(),
            new AuthenticationScheme("Bearer", null, typeof(JwtBearerHandler)), new JwtBearerOptions())
        {
            Principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim("preferred_username", "someone@elsewhere")]))
        };

        await new HetsJwtBearerEvents(null!, NullLogger<HetsJwtBearerEvents>.Instance).TokenValidated(context);

        Assert.False(context.Result.Succeeded);
        Assert.NotNull(context.Result.Failure);
    }

    private static int GetFreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }
}

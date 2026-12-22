using Microsoft.Extensions.Diagnostics.HealthChecks;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace HetsApi.HealthChecks
{
    /// <summary>
    /// Checks that the SSO realm serves its OpenID configuration, which browsers need to sign in and the API needs to
    /// validate tokens. It doesn't sign anyone in, so it can't detect an outage in IDIR or BCeID behind SSO.
    /// </summary>
    public class SignInHealthCheck : IHealthCheck
    {
        public const string HttpClientName = "HealthChecks";

        private readonly IHttpClientFactory _httpClientFactory;
        private readonly string _authority;

        public SignInHealthCheck(IHttpClientFactory httpClientFactory, string authority)
        {
            _httpClientFactory = httpClientFactory;
            _authority = authority.TrimEnd('/');
        }

        public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
        {
            using var client = _httpClientFactory.CreateClient(HttpClientName);
            using var response = await client.GetAsync($"{_authority}/.well-known/openid-configuration", cancellationToken);

            if (!response.IsSuccessStatusCode)
                return new HealthCheckResult(context.Registration.FailureStatus, $"SSO responded with {(int)response.StatusCode}.");

            // an error page served with a 200 fails to parse, and the health check service reports the exception as a failure
            using var configuration = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));

            return configuration.RootElement.TryGetProperty("issuer", out var issuer) && issuer.GetString()?.TrimEnd('/') == _authority
                ? HealthCheckResult.Healthy()
                : new HealthCheckResult(context.Registration.FailureStatus, "SSO returned an unexpected issuer.");
        }
    }
}

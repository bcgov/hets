using System;
using System.Linq;
using System.Net.Mime;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace HetsApi.HealthChecks
{
    public static class HealthCheckExtensions
    {
        public static void AddHetsHealthChecks(this IServiceCollection services, string connectionString)
        {
            services.AddHealthChecks()
                .AddTypeActivatedCheck<DatabaseHealthCheck>("database", HealthStatus.Unhealthy,
                    new[] { HealthCheckDefaults.Ready },
                    HealthCheckDefaults.Timeout, connectionString);
        }

        /// <summary>
        /// Maps the health endpoints:
        /// /health/live  - the process can serve requests; runs no dependency checks, so a database outage never restarts the pod.
        /// /health/ready - the essential dependencies work; returns 503 when one fails.
        /// /healthz      - the original endpoint, kept until the deployments use the two above. It returns 200 even when the
        ///                 database is down, because liveness probes still use it.
        /// </summary>
        public static void UseHetsHealthChecks(this IApplicationBuilder app)
        {
            app.UseHealthChecks("/health/live", CreateOptions(_ => false, StatusCodes.Status503ServiceUnavailable));
            app.UseHealthChecks("/health/ready", CreateOptions(IsReadyCheck, StatusCodes.Status503ServiceUnavailable));
            app.UseHealthChecks("/healthz", CreateOptions(IsReadyCheck, StatusCodes.Status200OK));
        }

        private static bool IsReadyCheck(HealthCheckRegistration check) => check.Tags.Contains(HealthCheckDefaults.Ready);

        private static HealthCheckOptions CreateOptions(Func<HealthCheckRegistration, bool> predicate, int failureStatusCode)
        {
            return new HealthCheckOptions
            {
                Predicate = predicate,
                ResultStatusCodes =
                {
                    [HealthStatus.Healthy] = StatusCodes.Status200OK,
                    [HealthStatus.Degraded] = failureStatusCode,
                    [HealthStatus.Unhealthy] = failureStatusCode
                },
                ResponseWriter = WriteReport
            };
        }

        private static Task WriteReport(HttpContext context, HealthReport report)
        {
            context.Response.ContentType = MediaTypeNames.Application.Json;

            return context.Response.WriteAsync(JsonSerializer.Serialize(new
            {
                status = report.Status.ToString(),
                checks = report.Entries.Select(e => new { key = e.Key, status = e.Value.Status.ToString() })
            }));
        }
    }
}

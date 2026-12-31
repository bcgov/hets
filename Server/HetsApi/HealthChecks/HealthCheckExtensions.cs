using System;
using System.Linq;
using System.Net.Http;
using System.Net.Mime;
using System.Text.Json;
using System.Threading.Tasks;
using Hangfire;
using Hangfire.PostgreSql;
using Hangfire.PostgreSql.Factories;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;

namespace HetsApi.HealthChecks
{
    public static class HealthCheckExtensions
    {
        public static void AddHetsHealthChecks(this IServiceCollection services, string connectionString, string authority)
        {
            services.AddHttpClient(SignInHealthCheck.HttpClientName)
                .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });

            services.AddSingleton<ComponentHealthReporter>();

            // Hangfire's own storage waits 600 seconds to connect and forever for a query. These limits stop abandoned checks from
            // piling up. The database has to enforce the query limit, because Hangfire overrides CommandTimeout; the keepalive ends
            // a query when the connection is lost. Created on first use, so an unreachable database doesn't stop the API from starting.
            var jobStorage = new Lazy<JobStorage>(() =>
            {
                var limits = new NpgsqlConnectionStringBuilder(connectionString)
                {
                    Timeout = 10,
                    Options = "-c statement_timeout=10000",
                    TcpKeepAlive = true,
                    TcpKeepAliveTime = 10,
                    TcpKeepAliveInterval = 5
                };
                var options = new PostgreSqlStorageOptions { PrepareSchemaIfNecessary = false };
                return new PostgreSqlStorage(new NpgsqlConnectionFactory(limits.ConnectionString, options), options);
            });

            services.AddHealthChecks()
                .AddTypeActivatedCheck<DatabaseHealthCheck>("database", HealthStatus.Unhealthy,
                    new[] { HealthCheckDefaults.Ready, HealthCheckDefaults.Component, HealthCheckDefaults.Critical },
                    HealthCheckDefaults.Timeout, connectionString)
                .AddTypeActivatedCheck<SignInHealthCheck>("sign-in", HealthStatus.Unhealthy,
                    new[] { HealthCheckDefaults.Component, HealthCheckDefaults.Critical }, HealthCheckDefaults.ComponentTimeout, authority ?? "")
                .Add(new HealthCheckRegistration("background-jobs",
                    _ => new BackgroundJobsHealthCheck(() => jobStorage.Value, TimeProvider.System),
                    HealthStatus.Unhealthy, new[] { HealthCheckDefaults.Component }, HealthCheckDefaults.ComponentTimeout));
        }

        /// <summary>
        /// Maps the health endpoints:
        /// /health/live  - the process can serve requests; runs no dependency checks, so a database outage never restarts the pod.
        /// /health/ready - the essential dependencies work; returns 503 when one fails.
        /// /healthz      - the original endpoint, kept until the deployments use the two above. It returns 200 even when the
        ///                 database is down, because liveness probes still use it.
        /// /health/components - the public status page's view of each component.
        /// </summary>
        public static void UseHetsHealthChecks(this IApplicationBuilder app)
        {
            app.UseHealthChecks("/health/live", CreateOptions(_ => false, StatusCodes.Status503ServiceUnavailable));
            app.UseHealthChecks("/health/ready", CreateOptions(IsReadyCheck, StatusCodes.Status503ServiceUnavailable));
            app.UseHealthChecks("/healthz", CreateOptions(IsReadyCheck, StatusCodes.Status200OK));

            app.MapWhen(context => context.Request.Path.Equals("/health/components"), branch => branch.Run(WriteComponentReport));
        }

        // Always returns 200 when the API can answer; the statuses are in the body. It leaves out host names and errors
        // because anyone can read it.
        private static async Task WriteComponentReport(HttpContext context)
        {
            var reporter = context.RequestServices.GetRequiredService<ComponentHealthReporter>();
            var report = await reporter.GetReportAsync(context.RequestAborted);

            context.Response.Headers["Cache-Control"] = "no-store";
            context.Response.ContentType = MediaTypeNames.Application.Json;
            await context.Response.WriteAsync(JsonSerializer.Serialize(report, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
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

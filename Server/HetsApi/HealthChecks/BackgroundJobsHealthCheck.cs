using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Hangfire;
using Hangfire.Storage.Monitoring;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace HetsApi.HealthChecks
{
    /// <summary>
    /// Reports whether Hangfire is running and its jobs (annual rollover, seniority recalculation and equipment type merge)
    /// succeed. Users start these jobs, and nothing else tells anyone when one fails.
    /// </summary>
    public class BackgroundJobsHealthCheck : IHealthCheck
    {
        /// <summary>Hangfire servers send a heartbeat every 30 seconds, but a crashed one stays listed for longer.</summary>
        public static readonly TimeSpan MaxHeartbeatAge = TimeSpan.FromMinutes(2);

        /// <summary>One job runs at a time, so a job may have to wait for a long one to finish.</summary>
        public static readonly TimeSpan MaxQueueTime = TimeSpan.FromHours(1);

        /// <summary>Hangfire keeps failed jobs until someone retries or deletes them, so old ones must stop counting.</summary>
        public static readonly TimeSpan FailureReportPeriod = TimeSpan.FromHours(24);

        private const int JobsToRead = 100;

        private readonly IServiceProvider _services;
        private readonly TimeProvider _timeProvider;

        public BackgroundJobsHealthCheck(IServiceProvider services, TimeProvider timeProvider)
        {
            _services = services;
            _timeProvider = timeProvider;
        }

        // Hangfire's storage API is synchronous and can't be cancelled. Running it on another thread lets the
        // health check timeout return on time.
        public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
        {
            return Task.Run(Check, CancellationToken.None).WaitAsync(cancellationToken);
        }

        private HealthCheckResult Check()
        {
            var monitoring = _services.GetRequiredService<JobStorage>().GetMonitoringApi();

            return Evaluate(
                monitoring.Servers().Select(x => x.Heartbeat),
                monitoring.EnqueuedJobs("default", 0, JobsToRead).Select(x => x.Value?.EnqueuedAt),
                monitoring.FailedJobs(0, JobsToRead).Select(x => x.Value).Where(x => x != null),
                _timeProvider.GetUtcNow().UtcDateTime);
        }

        public static HealthCheckResult Evaluate(
            IEnumerable<DateTime?> heartbeats, IEnumerable<DateTime?> enqueuedAt, IEnumerable<FailedJobDto> failedJobs, DateTime now)
        {
            if (!heartbeats.Any(x => now - x <= MaxHeartbeatAge))
                return HealthCheckResult.Unhealthy("No Hangfire server is running.");

            if (enqueuedAt.Any(x => now - x > MaxQueueTime))
                return HealthCheckResult.Unhealthy("Jobs are waiting too long to start.");

            var failed = failedJobs
                .Where(x => now - x.FailedAt <= FailureReportPeriod)
                .Select(x => x.Job?.Method.Name ?? "unknown")
                .Distinct()
                .ToArray();

            return failed.Length > 0
                ? HealthCheckResult.Degraded($"Failed in the last 24 hours: {string.Join(", ", failed)}.")
                : HealthCheckResult.Healthy();
        }
    }
}

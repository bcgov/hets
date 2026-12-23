using HetsApi.Observability;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace HetsApi.HealthChecks
{
    public record ComponentHealth(string Name, string Status);

    public record ComponentHealthReport(string Status, DateTimeOffset CheckedAt, IReadOnlyList<ComponentHealth> Components);

    /// <summary>
    /// Runs the component checks at most once per <see cref="CacheDuration"/>, however often the public endpoint is called,
    /// so callers can't use it to flood the database or SSO. Each run also updates the dependency metrics.
    /// </summary>
    public class ComponentHealthReporter
    {
        public const string Operational = "operational";
        public const string Degraded = "degraded";
        public const string Outage = "outage";

        public static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(1);

        private readonly HealthCheckService _healthChecks;
        private readonly TimeProvider _timeProvider;
        private readonly SemaphoreSlim _refreshLock = new(1, 1);
        private volatile ComponentHealthReport _latest;

        public ComponentHealthReporter(HealthCheckService healthChecks, TimeProvider timeProvider = null)
        {
            _healthChecks = healthChecks;
            _timeProvider = timeProvider ?? TimeProvider.System;
        }

        public async Task<ComponentHealthReport> GetReportAsync(CancellationToken cancellationToken)
        {
            if (IsFresh(_latest))
                return _latest;

            await _refreshLock.WaitAsync(cancellationToken);
            try
            {
                if (IsFresh(_latest))
                    return _latest;

                // not tied to the caller, so a caller that disconnects can't cancel a refresh others are waiting for
                var report = await _healthChecks.CheckHealthAsync(
                    check => check.Tags.Contains(HealthCheckDefaults.Component), CancellationToken.None);

                var checkedAt = _timeProvider.GetUtcNow();
                AppMetrics.RecordDependencies(report, checkedAt);

                return _latest = new ComponentHealthReport(
                    GetOverallStatus(report),
                    checkedAt,
                    report.Entries.Select(x => new ComponentHealth(x.Key, GetStatus(x.Value.Status))).ToArray());
            }
            finally
            {
                _refreshLock.Release();
            }
        }

        private bool IsFresh(ComponentHealthReport report)
        {
            return report != null && _timeProvider.GetUtcNow() - report.CheckedAt < CacheDuration;
        }

        private static string GetOverallStatus(HealthReport report)
        {
            if (report.Entries.Values.Any(x => x.Status == HealthStatus.Unhealthy && x.Tags.Contains(HealthCheckDefaults.Critical)))
                return Outage;

            return report.Status == HealthStatus.Healthy ? Operational : Degraded;
        }

        private static string GetStatus(HealthStatus status) => status switch
        {
            HealthStatus.Healthy => Operational,
            HealthStatus.Degraded => Degraded,
            _ => Outage
        };
    }
}

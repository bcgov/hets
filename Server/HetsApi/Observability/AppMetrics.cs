using HetsApi.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Prometheus;
using System;
using System.Linq;

namespace HetsApi.Observability
{
    /// <summary>
    /// The metrics OpenShift collects. The names are meant to be shared by the other ministry apps, which set their own
    /// "app" label, so one set of alerts and dashboards works for all of them.
    /// </summary>
    public static class AppMetrics
    {
        private const string App = "hets";

        private static readonly Gauge DependencyStatus = Metrics.CreateGauge("app_dependency_status",
            "Whether the app can use a dependency: 1 is working, 0.5 is partly working, 0 is failing.", "app", "dependency", "critical");

        private static readonly Gauge DependencyCheckDuration = Metrics.CreateGauge("app_dependency_check_duration_seconds",
            "How long the last check of a dependency took.", "app", "dependency");

        private static readonly Gauge DependencyLastCheck = Metrics.CreateGauge("app_dependency_last_check_timestamp_seconds",
            "When the dependencies were last checked, as a Unix time.", "app");

        private static readonly Counter SignInFailures = Metrics.CreateCounter("app_sign_in_failures_total",
            "Requests rejected because the API couldn't accept the sign-in token.", "app", "reason");

        static AppMetrics()
        {
            // a counter that first appears at 1 hides that first failure from rate() and increase()
            foreach (var reason in new[] { SignInFailureReasons.ExpiredToken, SignInFailureReasons.InvalidToken, SignInFailureReasons.UnknownUser, SignInFailureReasons.Error })
                SignInFailures.WithLabels(App, reason);
        }

        public static void RecordDependencies(HealthReport report, DateTimeOffset checkedAt)
        {
            foreach (var (name, entry) in report.Entries)
            {
                var critical = entry.Tags.Contains(HealthCheckDefaults.Critical) ? "true" : "false";

                DependencyStatus.WithLabels(App, name, critical).Set(entry.Status switch
                {
                    HealthStatus.Healthy => 1,
                    HealthStatus.Degraded => 0.5,
                    _ => 0
                });
                DependencyCheckDuration.WithLabels(App, name).Set(entry.Duration.TotalSeconds);
            }

            DependencyLastCheck.WithLabels(App).Set(checkedAt.ToUnixTimeSeconds());
        }

        public static void RecordSignInFailure(string reason) => SignInFailures.WithLabels(App, reason).Inc();
    }
}

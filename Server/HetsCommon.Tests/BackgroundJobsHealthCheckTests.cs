using Hangfire.Common;
using Hangfire.Storage.Monitoring;
using HetsApi.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Xunit;

namespace HetsCommon.Tests;

public class BackgroundJobsHealthCheckTests
{
    private static readonly DateTime Now = new(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void HealthyWhenAServerIsRunningAndNothingFailed()
    {
        Assert.Equal(HealthStatus.Healthy, Evaluate(heartbeat: Now.AddSeconds(-30)).Status);
    }

    [Fact]
    public void UnhealthyWhenOnlyACrashedServerIsStillListed()
    {
        Assert.Equal(HealthStatus.Unhealthy, Evaluate(heartbeat: Now.AddMinutes(-3)).Status);
    }

    [Theory]
    [InlineData(59, HealthStatus.Healthy)]
    [InlineData(61, HealthStatus.Unhealthy)]
    public void UnhealthyWhenAJobWaitsTooLong(int minutes, HealthStatus expected)
    {
        Assert.Equal(expected, Evaluate(enqueuedAt: Now.AddMinutes(-minutes)).Status);
    }

    [Theory]
    [InlineData(23, HealthStatus.Degraded)]
    [InlineData(25, HealthStatus.Healthy)]
    public void DegradedForADayAfterAJobFails(int hours, HealthStatus expected)
    {
        Assert.Equal(expected, Evaluate(failedAt: Now.AddHours(-hours)).Status);
    }

    [Fact]
    public void NamesTheFailedJob()
    {
        Assert.Contains(nameof(SampleJob), Evaluate(failedAt: Now).Description);
    }

    public static void SampleJob()
    {
    }

    private static HealthCheckResult Evaluate(DateTime? heartbeat = null, DateTime? enqueuedAt = null, DateTime? failedAt = null)
    {
        DateTime?[] enqueued = enqueuedAt == null ? [] : [enqueuedAt];
        FailedJobDto[] failed = failedAt == null ? [] : [new() { FailedAt = failedAt, Job = Job.FromExpression(() => SampleJob()) }];

        return BackgroundJobsHealthCheck.Evaluate([heartbeat ?? Now], enqueued, failed, Now);
    }
}

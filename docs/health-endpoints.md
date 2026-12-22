# Health endpoints

| Endpoint | Use it for | On failure |
| --- | --- | --- |
| `/health/live` | API liveness and startup probes. Runs no dependency checks. | No response |
| `/health/ready` | API readiness probe and uptime monitoring. Checks the database. | 503 |
| `/health/components` | The public status page. | 200, with the failure in the body |
| `/healthz` on the API | Existing deployments only. Remove it once the probes use the endpoints above. | 200, with the failure in the body |
| `/healthz` on the client | The client pod's own probes. It doesn't check the API. | No response |

The client exposes `/health/ready` and `/health/components` publicly, for example `https://hets.th.gov.bc.ca/health/ready`. It returns
404 for the other `/health/` paths.

## Components

`/health/components` returns `operational`, `degraded` or `outage` for each component. Results are cached for 30 seconds.

```json
{
  "status": "degraded",
  "checkedAt": "2026-12-22T19:00:00+00:00",
  "components": [
    { "name": "database", "status": "operational" },
    { "name": "sign-in", "status": "operational" },
    { "name": "background-jobs", "status": "degraded" }
  ]
}
```

| Component | What is checked |
| --- | --- |
| `database` | A query succeeds. Critical. |
| `sign-in` | SSO serves the realm's OpenID configuration. Critical. It doesn't sign in, so it can't detect an IDIR or BCeID outage. |
| `background-jobs` | A Hangfire server is running, no job has waited over an hour to start, and no job failed in the last 24 hours. |

A failed job stops counting when someone retries it successfully or deletes it in the Hangfire dashboard. An annual rollover that
stops early because of missing data counts as a success, because the job doesn't fail.

The overall status is `outage` when a critical component is out, and `degraded` when any other component has a problem.
A monitor must read `status` in the body, and treat an error or no response as an outage.

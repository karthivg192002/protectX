using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace protectZ.api.Modules.Health;

[ApiController]
[AllowAnonymous]
[Route("health")]
[DisableRateLimiting]
public sealed class HealthController(HealthCheckService health) : ControllerBase
{
    /// <summary>Liveness only: there are no dependencies to check until persistence is in use (P1-04).</summary>
    [HttpGet("live")]
    [HttpHead("live")]
    public async Task<IActionResult> Live(CancellationToken ct)
    {
        var report = await health.CheckHealthAsync(ct);
        return new ContentResult
        {
            Content = report.Status.ToString(),
            ContentType = "text/plain",
            StatusCode = report.Status == HealthStatus.Unhealthy
                ? StatusCodes.Status503ServiceUnavailable
                : StatusCodes.Status200OK,
        };
    }
}

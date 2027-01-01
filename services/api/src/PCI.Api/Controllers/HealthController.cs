using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PCI.Infrastructure.Persistence;

namespace PCI.Api.Controllers;

[ApiController]
[Route("api/v1/health")]
public class HealthController : ControllerBase
{
    private readonly PciDbContext _db;

    public HealthController(PciDbContext db)
    {
        _db = db;
    }

    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> Get(CancellationToken ct)
    {
        var dbReachable = await _db.Database.CanConnectAsync(ct);
        return Ok(new
        {
            status = dbReachable ? "Healthy" : "Degraded",
            database = dbReachable ? "Connected" : "Unreachable",
            timestamp = DateTimeOffset.UtcNow
        });
    }
}

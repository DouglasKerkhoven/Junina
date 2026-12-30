using curitibano.microservico.junina.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace curitibano.microservico.junina.Controllers;

[ApiController]
[Route("api/edge")]
public sealed class EdgeController(EdgeAccess access) : ControllerBase
{
    [HttpGet("me")]
    [Authorize(Policy = EdgePermissions.IdentityRead)]
    public IActionResult Me()
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(new { edgeId = access.Device!.EdgeId, state = access.Device.State.ToString(),
            credentialVersion = access.Device.CredentialVersion });
    }

    [HttpPost("heartbeat")]
    [Authorize(Policy = EdgePermissions.HeartbeatWrite)]
    public IActionResult Heartbeat() => Ok(new { edgeId = access.Device!.EdgeId, receivedAt = DateTimeOffset.UtcNow });
}

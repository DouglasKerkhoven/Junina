using curitibano.microservico.junina.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace curitibano.microservico.junina.Controllers;

[ApiController]
[Route("api/me/permissions")]
[Authorize(Policy = PermissionCatalog.IdentityPolicy)]
public sealed class PermissionsController(IPermissionResolver resolver, ILogger<PermissionsController> logger) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken cancellationToken)
    {
        var identity = AuthenticatedIdentity.From(User);
        if (identity is null) return Forbid();
        try
        {
            var permissions = await resolver.ResolveAsync(identity, cancellationToken);
            Response.Headers.CacheControl = "no-store";
            return Ok(new { permissions = permissions.Where(PermissionCatalog.IsCommercial).Order(StringComparer.Ordinal).ToArray() });
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning("Permission resolution failed.");
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        }
    }
}

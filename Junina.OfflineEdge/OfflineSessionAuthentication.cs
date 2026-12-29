using System.Security.Claims;
using System.Text.Encodings.Web;
using Junina.OfflineSecurity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace Junina.OfflineEdge;

public sealed class OfflineSessionAuthentication(
    IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder,
    OfflineRuntime runtime) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "OfflineSession";
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var value = Request.Headers.Authorization.ToString();
        if (!value.StartsWith(SchemeName + " ", StringComparison.Ordinal))
            return Task.FromResult(AuthenticateResult.NoResult());
        try
        {
            var grant = runtime.AuthenticateSession(value[(SchemeName.Length + 1)..], LabSecurityAudit.Correlation(Context));
            var identity = new ClaimsIdentity([new Claim("grant_id", grant.GrantId.ToString("D"))], SchemeName);
            return Task.FromResult(AuthenticateResult.Success(
                new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
        }
        catch (OfflineDenied) { return Task.FromResult(AuthenticateResult.Fail("Invalid local session.")); }
    }
}

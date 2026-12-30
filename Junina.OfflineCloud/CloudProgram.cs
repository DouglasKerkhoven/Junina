using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using Junina.OfflineSecurity;
using Junina.SecurityAudit;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;

namespace Junina.OfflineCloud;

public sealed record CloudControl(long Version, long AuthorizationVersion, int KeyVersion, bool RemovePrevious,
    bool EdgeActive, bool OperatorRevoked, Guid[] RevokedGrants, string[] RevokedKeys);

public sealed class CloudStateProvider(IConfiguration configuration, OfflineGrantIssuer issuer, TimeProvider time)
{
    private readonly object gate = new();
    private long lastVersion;
    private string? fingerprint;

    public TrustedState Read()
    {
        lock (gate)
        {
            var bytes = File.ReadAllBytes(configuration["OfflineLab:ControlFile"]!);
            var control = JsonSerializer.Deserialize<CloudControl>(bytes, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                ?? throw new OfflineDenied("invalid-control");
            var hash = Convert.ToHexString(SHA256.HashData(bytes));
            if (control.Version < lastVersion || (control.Version == lastVersion && fingerprint != hash) ||
                control.AuthorizationVersion < 1) throw new OfflineDenied("control-rollback");
            var keys = issuer.Rotate(control.KeyVersion, control.RemovePrevious);
            lastVersion = control.Version;
            fingerprint = hash;
            var identity = new OperatorId(configuration["OfflineLab:OperatorIssuer"]!, configuration["OfflineLab:OperatorSubject"]!);
            var publicKey = File.ReadAllText(configuration["OfflineLab:OperatorPublicKey"]!).Trim();
            var credentialId = Convert.ToHexString(SHA256.HashData(Convert.FromBase64String(publicKey)));
            var op = new LocalOperator(identity, credentialId, publicKey, control.AuthorizationVersion,
                [OfflineFormat.Read], control.OperatorRevoked);
            return new(control.Version, time.GetUtcNow(), Guid.Parse(configuration["OfflineLab:EdgeId"]!),
                control.EdgeActive, keys, [op], control.RevokedGrants, control.RevokedKeys);
        }
    }
}

public static class CloudProgram
{
    private static string? Claim(ClaimsPrincipal p, string name)
    {
        var values = p.FindAll(name).Select(c => c.Value).Distinct(StringComparer.Ordinal).ToArray();
        return values.Length == 1 ? values[0] : null;
    }

    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        if (!builder.Environment.IsEnvironment("Homologation") || builder.Configuration["OfflineLab:Enabled"] != "true")
            throw new InvalidOperationException("Offline laboratory is disabled.");
        var config = builder.Configuration;
        var authority = config["OfflineLab:Authority"] ?? throw new InvalidOperationException();
        if (!Uri.TryCreate(authority, UriKind.Absolute, out var uri) || uri.Scheme != "https")
            throw new InvalidOperationException("HTTPS authority required.");
        builder.Services.AddSingleton(TimeProvider.System);
        LabSecurityAudit.Add(builder.Services, builder.Configuration, builder.Environment);
        builder.Services.AddSingleton((builder.Configuration.GetSection("OfflineLimits").Get<OfflineLimits>() ?? new OfflineLimits()).Checked());
        builder.Services.AddSingleton<OfflineGrantIssuer>();
        builder.Services.AddSingleton<CloudStateProvider>();
        void Jwt(JwtBearerOptions options, string audience)
        {
            options.Authority = authority;
            options.MapInboundClaims = false;
            options.RequireHttpsMetadata = true;
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true, ValidIssuer = authority, ValidateAudience = true, ValidAudience = audience,
                ValidateLifetime = true, RequireExpirationTime = true, ValidateIssuerSigningKey = true,
                RequireSignedTokens = true, ValidTypes = ["at+jwt", "application/at+jwt"], ClockSkew = TimeSpan.FromSeconds(30)
            };
        }
        builder.Services.AddAuthentication()
            .AddJwtBearer("Human", o => Jwt(o, "junina-api"))
            .AddJwtBearer("Device", o => Jwt(o, "junina-edge"));
        builder.Services.AddAuthorization(o =>
        {
            o.FallbackPolicy = new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder()
                .RequireAssertion(_ => false).Build();
            o.AddPolicy("human", p => p.AddAuthenticationSchemes("Human").RequireAuthenticatedUser()
                .RequireAssertion(c => Claim(c.User, "azp") == "junina-probe" &&
                    Claim(c.User, "iss") == config["OfflineLab:OperatorIssuer"] &&
                    Claim(c.User, "sub") == config["OfflineLab:OperatorSubject"]));
            o.AddPolicy("device", p => p.AddAuthenticationSchemes("Device").RequireAuthenticatedUser()
                .RequireAssertion(c => Claim(c.User, "azp") == "junina-edge-b" &&
                    Claim(c.User, "iss") == authority && Claim(c.User, "sub") == config["OfflineLab:EdgeSubject"]));
        });
        var app = builder.Build();
        LabSecurityAudit.Use(app);
        app.Use(async (http, next) =>
        {
            await next();
            if (http.Response.StatusCode is 401 or 403 && http.Request.Path.StartsWithSegments("/lab") && !LabSecurityAudit.WasHandled(http))
            {
                var recorder = http.RequestServices.GetRequiredService<SecurityAuditRecorder>();
                bool device = http.Request.Path.StartsWithSegments("/lab/trust");
                var actor = AuditActor.Anonymous();
                if (http.Response.StatusCode == 403 && http.User.Identity?.IsAuthenticated == true &&
                    Claim(http.User, "iss") is string issuer && Claim(http.User, "sub") is string subject)
                    actor = device ? AuditActor.Edge(issuer, subject) : AuditActor.Human(issuer, subject);
                LabSecurityAudit.Write(recorder, http, device ? SecurityAuditEventType.EdgeAuthenticationFailed : SecurityAuditEventType.OfflineGrantRejected,
                    actor, device ? AuditReason.UnknownDevice : AuditReason.PermissionDenied);
            }
        });
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapGet("/health", () => Results.Ok()).AllowAnonymous();
        app.MapGet("/lab/trust", (CloudStateProvider provider, HttpContext http, SecurityAuditRecorder audit) =>
        {
            LabSecurityAudit.Handled(http);
            try
            {
                var state = provider.Read();
                var actor = AuditActor.Edge(Claim(http.User, "iss")!, Claim(http.User, "sub")!, state.EdgeId);
                LabSecurityAudit.Write(audit, http, SecurityAuditEventType.EdgeAuthenticationSucceeded, actor);
                return Results.Json(state);
            }
            catch (Exception) { return Results.StatusCode(503); }
        }).RequireAuthorization("device");
        app.MapPost("/lab/issue", (ClaimsPrincipal user, CloudStateProvider provider, OfflineGrantIssuer signer, ILoggerFactory logs, HttpContext http, SecurityAuditRecorder audit) =>
        {
            LabSecurityAudit.Handled(http);
            try
            {
                var state = provider.Read();
                var identity = new OperatorId(Claim(user, "iss")!, Claim(user, "sub")!);
                var token = signer.Issue(identity, state);
                LabSecurityAudit.Write(audit, http, SecurityAuditEventType.OfflineGrantIssued,
                    AuditActor.Human(identity.Issuer, identity.Subject, state.EdgeId));
                logs.CreateLogger("OfflineSecurity").LogInformation("grant.issued {Correlation}", LabSecurityAudit.Correlation(http));
                return Results.Json(new { grant = token });
            }
            catch (OfflineDenied)
            {
                LabSecurityAudit.Write(audit, http, SecurityAuditEventType.OfflineGrantRejected,
                    AuditActor.Human(Claim(user, "iss")!, Claim(user, "sub")!), AuditReason.PermissionDenied);
                return Results.StatusCode(403);
            }
            catch (Exception) { return Results.StatusCode(503); }
        }).RequireAuthorization("human");
        // Initialize the signing key before serving either endpoint.
        using (var scope = app.Services.CreateScope())
            scope.ServiceProvider.GetRequiredService<CloudStateProvider>().Read();
        app.Run();
    }
}

using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using Junina.TenantPersistence;
using Junina.SecurityAudit;
using curitibano.microservico.junina.Security.Tenancy;
using Microsoft.AspNetCore.Authorization;

namespace curitibano.microservico.junina.Security.Granular;

public interface IAuthorizationSource
{
    ValueTask<AuthorizationSnapshot?> ReadAsync(AuthenticatedIdentity identity, TenantContext tenant, CancellationToken ct);
}

// The fixture is server-owned and read on every decision. There is no positive cache.
public sealed class HomologationAuthorizationSource(string path) : IAuthorizationSource
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) {
        Converters = { new JsonStringEnumConverter() }
    };
    public async ValueTask<AuthorizationSnapshot?> ReadAsync(AuthenticatedIdentity identity, TenantContext tenant, CancellationToken ct)
    {
        await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        if (file.Length > 1_048_576) throw new InvalidDataException("Authorization fixture too large.");
        var rows = await JsonSerializer.DeserializeAsync<AuthorizationSnapshot[]>(file, Options, ct)
            ?? throw new InvalidDataException("Invalid authorization fixture.");
        static bool ScopeValid(AuthorizationScope s) => s is not null && s.Id != Guid.Empty &&
            s.Kind is LabResourceKind.Tenant or LabResourceKind.Company or LabResourceKind.Establishment or LabResourceKind.Event;
        if (rows.Any(x => x is null || x.Identity is null || string.IsNullOrWhiteSpace(x.Identity.Issuer) ||
                string.IsNullOrWhiteSpace(x.Identity.Subject) || x.TenantId == Guid.Empty || x.MembershipId == Guid.Empty ||
                x.Version.Value < 1 || x.Assignments is null || x.Grants is null ||
                x.Assignments.Any(a => a is null || a.TenantId != x.TenantId || a.MembershipId != x.MembershipId ||
                    !GranularCatalog.Roles.ContainsKey(a.Role) || !ScopeValid(a.Scope) || a.ExpiresAt <= a.NotBefore) ||
                x.Grants.Any(g => g is null || g.TenantId != x.TenantId || g.MembershipId != x.MembershipId ||
                    !GranularCatalog.Permissions.ContainsKey(g.Permission) || !ScopeValid(g.Scope) || g.ExpiresAt <= g.NotBefore)) ||
            rows.GroupBy(x => (x.Identity, x.TenantId)).Any(g => g.Count() != 1))
            throw new InvalidDataException("Invalid authorization fixture.");
        return rows.SingleOrDefault(x => x.Identity == identity && x.TenantId == tenant.TenantId.Value &&
            x.MembershipId == tenant.MembershipId);
    }
}

public sealed class GranularEvaluator(ITenantContextAccessor accessor, ITenantContextResolver memberships,
    IAuthorizationSource source, TimeProvider clock)
{
    public async Task<AuthorizationDecision> EvaluateAsync(ClaimsPrincipal principal, ResourceAuthorization request, CancellationToken ct)
    {
        var current = accessor.Current;
        var version = new AuthorizationVersion(current?.AuthorizationVersion ?? 0);
        AuthorizationDecision No(DecisionReason reason) => new(false, reason, version);
        var identity = AuthenticatedIdentity.From(principal);
        if (identity is null || current is null || current.Identity != identity) return No(DecisionReason.Identity);
        if (!GranularCatalog.Permissions.TryGetValue(request.Permission, out var permission) || !permission.Implemented)
            return No(DecisionReason.UnknownPermission);
        if (request.Resource.TenantId != current.TenantId.Value || request.Resource.Kind != permission.Target)
            return No(DecisionReason.Scope);
        try {
            var fresh = await memberships.ResolveAsync(principal, current.TenantId, current.CorrelationId, ct);
            if (fresh.Status == TenantResolutionStatus.Unavailable) return No(DecisionReason.Source);
            if (fresh.Context is not { } link || link.MembershipId != current.MembershipId) return No(DecisionReason.Membership);
            if (link.AuthorizationVersion != current.AuthorizationVersion) return No(DecisionReason.Version);
            var snapshot = await source.ReadAsync(identity, link, ct);
            if (snapshot is null) return No(DecisionReason.Denied);
            if (snapshot.Identity != identity || snapshot.TenantId != current.TenantId.Value ||
                snapshot.MembershipId != current.MembershipId || snapshot.Version != version) return No(DecisionReason.Version);
            var now = clock.GetUtcNow();
            bool Matches(AuthorizationScope scope) => permission.InheritedFrom.Contains(scope.Kind) &&
                request.Resource.Ancestor(scope.Kind) == scope.Id && scope.Id != Guid.Empty;
            bool Active(DateTimeOffset start, DateTimeOffset end, bool revoked) => !revoked && start <= now && now < end;
            var grants = snapshot.Grants.Where(g => g.TenantId == current.TenantId.Value &&
                g.MembershipId == current.MembershipId && g.Permission == request.Permission && Matches(g.Scope)).ToArray();
            if (grants.Any(g => g.Deny && Active(g.NotBefore, g.ExpiresAt, g.Revoked))) return No(DecisionReason.Denied);
            var roles = snapshot.Assignments.Where(a => a.TenantId == current.TenantId.Value &&
                a.MembershipId == current.MembershipId && Matches(a.Scope) && GranularCatalog.RoleAllows(a.Role, request.Permission)).ToArray();
            if (grants.Any(g => !g.Deny && Active(g.NotBefore, g.ExpiresAt, g.Revoked)) ||
                roles.Any(a => Active(a.NotBefore, a.ExpiresAt, a.Revoked))) return new(true, DecisionReason.Allowed, version);
            if (grants.Any(g => g.Revoked) || roles.Any(a => a.Revoked)) return No(DecisionReason.Revoked);
            if (grants.Length > 0 || roles.Length > 0) return No(DecisionReason.Expired);
            return No(DecisionReason.Scope);
        }
        catch (Exception) when (!ct.IsCancellationRequested) { return No(DecisionReason.Source); }
    }
}

public sealed class GranularRequirement : IAuthorizationRequirement;
public sealed class GranularAuthorizationHandler(GranularEvaluator evaluator, RequestAudit audit, IHttpContextAccessor http)
    : AuthorizationHandler<GranularRequirement, ResourceAuthorization>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, GranularRequirement requirement,
        ResourceAuthorization resource)
    {
        var decision = await evaluator.EvaluateAsync(context.User, resource, http.HttpContext?.RequestAborted ?? CancellationToken.None);
        resource.Decision = decision;
        var type = decision.Reason switch {
            DecisionReason.Allowed => SecurityAuditEventType.GranularAllowed,
            DecisionReason.Source => SecurityAuditEventType.GranularSourceFailed,
            DecisionReason.Expired => SecurityAuditEventType.GranularExpired,
            DecisionReason.Revoked => SecurityAuditEventType.GranularRevoked,
            DecisionReason.Version => SecurityAuditEventType.GranularVersionChanged,
            DecisionReason.Scope => SecurityAuditEventType.GranularScopeDenied,
            _ => SecurityAuditEventType.GranularDenied
        };
        audit.Write(type, reason: decision.Allowed ? AuditReason.None : AuditReason.PermissionDenied);
        if (decision.Allowed) context.Succeed(requirement);
    }
}

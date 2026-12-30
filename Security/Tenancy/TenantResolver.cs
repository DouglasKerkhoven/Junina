using System.Security.Claims;
using Junina.SecurityAudit;

namespace curitibano.microservico.junina.Security.Tenancy;

public sealed class TenantContextResolver(ITenantMembershipStore store) : ITenantContextResolver
{
    public async Task<IReadOnlyList<TenantLink>> ListAsync(ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        var identity = AuthenticatedIdentity.From(principal);
        if (identity is null) return [];
        var links = await store.ListAsync(identity, cancellationToken);
        return links.Where(x => Valid(x, identity)).ToArray();
    }

    private static bool Valid(TenantLink link, AuthenticatedIdentity identity) =>
        link.Membership.Identity == identity && link.Membership.TenantId == link.Tenant.Id
        && link.Tenant.Id.Value != Guid.Empty && link.Membership.Id != Guid.Empty
        && link.Membership.AuthorizationVersion > 0 && link.Tenant.Status == TenantStatus.Active
        && link.Membership.Status == MembershipStatus.Active;

    public async Task<TenantResolution> ResolveAsync(ClaimsPrincipal principal, TenantId tenantId,
        Guid correlationId, CancellationToken cancellationToken)
    {
        var identity = AuthenticatedIdentity.From(principal);
        if (identity is null || tenantId.Value == Guid.Empty || correlationId == Guid.Empty)
            return new(TenantResolutionStatus.Denied, Reason: AuditReason.PermissionDenied);
        try
        {
            var links = await store.ListAsync(identity, cancellationToken);
            var matches = links.Where(x => x.Tenant.Id == tenantId && x.Membership.Identity == identity
                && x.Membership.TenantId == tenantId).ToArray();
            if (matches.Length != 1) return new(TenantResolutionStatus.Denied, Reason: AuditReason.NotFound);
            var link = matches[0];
            if (link.Tenant.Status != TenantStatus.Active)
                return new(TenantResolutionStatus.Denied, Reason: AuditReason.TenantSuspended);
            if (link.Membership.Status == MembershipStatus.Revoked)
                return new(TenantResolutionStatus.Denied, Reason: AuditReason.Revoked);
            if (!Valid(link, identity)) return new(TenantResolutionStatus.Denied, Reason: AuditReason.PermissionDenied);
            return new(TenantResolutionStatus.Resolved, new(tenantId, identity, link.Membership.Id,
                link.Membership.Status, link.Membership.AuthorizationVersion, correlationId));
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            return new(TenantResolutionStatus.Unavailable, Reason: AuditReason.StorageFailure);
        }
    }
}


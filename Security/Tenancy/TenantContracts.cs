using System.Security.Claims;

namespace curitibano.microservico.junina.Security.Tenancy;

public readonly record struct TenantId
{
    public Guid Value { get; }
    public TenantId(Guid value)
    {
        if (value == Guid.Empty) throw new ArgumentException("Empty tenant identifier.");
        Value = value;
    }
    public static bool TryParse(string? text, out TenantId id)
    {
        id = default;
        if (text is null || text.Length != 36 || !Guid.TryParseExact(text, "D", out var value) || value == Guid.Empty) return false;
        id = new(value);
        return true;
    }
    public override string ToString() => Value.ToString("D");
}

public enum TenantStatus { Active = 1, Suspended = 2 }
public enum MembershipStatus { Active = 1, Suspended = 2, Revoked = 3 }
public sealed record Tenant(TenantId Id, string Name, TenantStatus Status);
public sealed record TenantMembership(Guid Id, TenantId TenantId, AuthenticatedIdentity Identity,
    MembershipStatus Status, int AuthorizationVersion);
public sealed record TenantLink(Tenant Tenant, TenantMembership Membership);
public sealed record TenantContext(TenantId TenantId, AuthenticatedIdentity Identity, Guid MembershipId,
    MembershipStatus MembershipStatus, int AuthorizationVersion, Guid CorrelationId);
public enum TenantResolutionStatus { Resolved, MissingSelection, InvalidSelection, Denied, Unavailable }
public sealed record TenantResolution(TenantResolutionStatus Status, TenantContext? Context = null,
    Junina.SecurityAudit.AuditReason Reason = Junina.SecurityAudit.AuditReason.None);
public interface ITenantMembershipStore
{
    ValueTask<IReadOnlyList<TenantLink>> ListAsync(AuthenticatedIdentity identity, CancellationToken cancellationToken);
}
public interface ITenantContextResolver
{
    Task<TenantResolution> ResolveAsync(ClaimsPrincipal principal, TenantId tenantId, Guid correlationId, CancellationToken cancellationToken);
    Task<IReadOnlyList<TenantLink>> ListAsync(ClaimsPrincipal principal, CancellationToken cancellationToken);
}
public interface ITenantContextAccessor { TenantContext? Current { get; } }
internal sealed class TenantContextState : ITenantContextAccessor
{
    public TenantContext? Current { get; private set; }
    internal TenantResolution? Resolution { get; private set; }
    internal void Set(TenantResolution resolution)
    {
        Resolution = resolution;
        Current = resolution.Status == TenantResolutionStatus.Resolved ? resolution.Context : null;
    }
}


using Junina.TenantPersistence;
using curitibano.microservico.junina.Security.Tenancy;

namespace curitibano.microservico.junina.Security.Granular;

public readonly record struct AuthorizationVersion(int Value);
public sealed record AuthorizationScope(LabResourceKind Kind, Guid Id);
public sealed record ResourceDescriptor(LabResourceKind Kind, Guid Id, Guid TenantId,
    Guid? CompanyId, Guid? EstablishmentId, Guid? EventId)
{
    public static ResourceDescriptor From(LabResource row) =>
        new(row.Kind, row.Id, row.TenantId, row.CompanyId, row.EstablishmentId, row.EventId);
    public Guid? Ancestor(LabResourceKind kind) => kind switch {
        LabResourceKind.Tenant => TenantId, LabResourceKind.Company => CompanyId,
        LabResourceKind.Establishment => EstablishmentId, LabResourceKind.Event => EventId,
        _ => null
    };
}
public sealed record Role(string Name);
public sealed record Permission(string Name, LabResourceKind Target, bool Implemented, IReadOnlySet<LabResourceKind> InheritedFrom);
public sealed record RolePermission(string Role, string Permission);
public sealed record RoleAssignment(Guid TenantId, Guid MembershipId, string Role, AuthorizationScope Scope,
    DateTimeOffset NotBefore, DateTimeOffset ExpiresAt, bool Revoked);
public sealed record PermissionGrant(Guid TenantId, Guid MembershipId, string Permission, AuthorizationScope Scope,
    DateTimeOffset NotBefore, DateTimeOffset ExpiresAt, bool Revoked, bool Deny);
public sealed record AuthorizationSnapshot(AuthenticatedIdentity Identity, Guid TenantId, Guid MembershipId,
    AuthorizationVersion Version, RoleAssignment[] Assignments, PermissionGrant[] Grants);
public enum DecisionReason { Allowed, Identity, Membership, Version, Source, UnknownPermission, Scope, Expired, Revoked, Denied }
public sealed record AuthorizationDecision(bool Allowed, DecisionReason Reason, AuthorizationVersion Version);
public sealed record ResourceAuthorization(string Permission, ResourceDescriptor Resource)
{
    public AuthorizationDecision? Decision { get; internal set; }
}

public static class GranularCatalog
{
    public const int Version = 1;
    private static readonly LabResourceKind T = LabResourceKind.Tenant, C = LabResourceKind.Company,
        E = LabResourceKind.Establishment, V = LabResourceKind.Event;
    private static Permission P(string name, LabResourceKind target, params LabResourceKind[] scopes) =>
        new(name, target, true, scopes.ToHashSet());
    private static Permission Reserved(string name) => new(name, LabResourceKind.CashRegister, false, new HashSet<LabResourceKind>());
    public static IReadOnlyDictionary<string, Permission> Permissions { get; } = new[] {
        P("tenant.read", T, T), P("company.read", C, T, C),
        P("establishment.read", E, T, C, E), P("event.read", V, T, C, E, V),
        P("product.read", LabResourceKind.Product, T, C), P("product.create", C, T, C),
        P("inventory.read", LabResourceKind.Inventory, T, C, E),
        Reserved("product.update"), Reserved("product.deactivate"), Reserved("inventory.adjust"),
        Reserved("sale.create"), Reserved("sale.read"), Reserved("sale.cancel"), Reserved("payment.read"),
        Reserved("cashregister.open"), Reserved("cashregister.close"), Reserved("report.read"),
        Reserved("report.export"), Reserved("audit.read")
    }.ToDictionary(p => p.Name, StringComparer.Ordinal);

    // Every permission is listed explicitly. Platform administration has no commercial grants.
    public static IReadOnlyDictionary<string, Role> Roles { get; } = new[] {
        "PlatformAdministrator", "TenantAdministrator", "CompanyAdministrator", "EstablishmentManager",
        "EventSupervisor", "CashierOperator", "InventoryOperator", "Auditor"
    }.ToDictionary(x => x, x => new Role(x), StringComparer.Ordinal);
    private static readonly IReadOnlyDictionary<string, string[]> RolePermissions = new Dictionary<string, string[]>(StringComparer.Ordinal) {
        ["PlatformAdministrator"] = [],
        ["TenantAdministrator"] = ["tenant.read", "company.read", "establishment.read", "event.read", "product.read", "product.create", "inventory.read"],
        ["CompanyAdministrator"] = ["company.read", "establishment.read", "event.read", "product.read", "product.create", "inventory.read"],
        ["EstablishmentManager"] = ["establishment.read", "event.read", "inventory.read"],
        ["EventSupervisor"] = ["event.read"], ["CashierOperator"] = ["product.read"],
        ["InventoryOperator"] = ["product.read", "inventory.read"],
        ["Auditor"] = ["tenant.read", "company.read", "establishment.read", "event.read", "product.read", "inventory.read"]
    };
    public static IEnumerable<RolePermission> Links => RolePermissions.SelectMany(r => r.Value.Select(p => new RolePermission(r.Key, p)));
    public static bool RoleAllows(string role, string permission) =>
        RolePermissions.TryGetValue(role, out var values) && values.Contains(permission, StringComparer.Ordinal);
}

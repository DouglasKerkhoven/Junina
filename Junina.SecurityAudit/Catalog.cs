namespace Junina.SecurityAudit;

public enum SecurityAuditEventType
{
    AuthenticationSucceeded, AuthenticationFailed, TokenRejected, AuthenticationSessionEnded,
    AuthorizationGranted, AuthorizationDenied, PermissionsChanged,
    EdgeAuthenticationSucceeded, EdgeAuthenticationFailed, EdgeIdentityRejected, EdgeSuspended, EdgeRevoked, EdgeCredentialRotated,
    OfflineGrantIssued, OfflineGrantRejected, OfflineAuthenticationSucceeded, OfflineAuthenticationFailed,
    OfflineChallengeReplay, OfflineSessionCreated, OfflineSessionExpired, OfflineSessionEnded, OfflinePermissionDenied,
    OfflineClockRegression, OfflineTrustUpdated, OfflineTrustRollback, OfflineRevocationReceived, OfflineKeyRotated,
    OfflineConnectivityLost, OfflineConnectivityRestored,
    SaleCreated, SaleRejected, SaleReplay, ItemCreated, ItemUpdated, ItemDeactivated, StockDebited,
    AuditIntegrityFailed, AuditStorageFailed, AuditCapacityExceeded, TokenValidated, TenantResolved, TenantResolutionDenied, TenantResolutionFailed, TenantSelectionInvalid, TenantPersistenceRead, TenantPersistenceFailed, TenantPersistenceDenied, TenantPersistenceIntegrityFailed, TenantPersistenceSessionFailed,
    GranularAllowed, GranularDenied, GranularScopeDenied, GranularExpired, GranularRevoked, GranularSourceFailed, GranularVersionChanged
}
public enum AuditSeverity { Information, Warning, Critical }
public enum AuditOutcome { Success, Denied, Failure, Observed }
public enum AuditActorType { Human, Edge, OfflineOperator, System, Anonymous, Unknown }
public enum AuditSource { CommercialApi, Cloud, Edge, OfflineSecurity }
public enum AuditResource { Authentication, Authorization, Edge, OfflineGrant, OfflineSession, Trust, Key, Sale, Item, Stock, Audit }
public enum AuditReason
{
    None, InvalidToken, MissingIdentity, PermissionDenied, UnknownDevice, DeviceSuspended, DeviceRevoked,
    InvalidGrant, InvalidProof, ChallengeUsed, Expired, Revoked, ClockRegression, StateRollback,
    ConnectivityUnavailable, Connected, Updated, Rotated, InvalidRequest, Conflict, NotFound, StorageFailure,
    CapacityExceeded, IntegrityFailure, UnexpectedFailure, IdempotentReplay, TenantSuspended
}
public sealed record AuditDefinition(string Name, AuditSeverity Severity, AuditOutcome Outcome,
    AuditResource Resource, string Action);

public static class SecurityAuditCatalog
{
    private static readonly Dictionary<SecurityAuditEventType, AuditDefinition> Entries = new()
    {
        [SecurityAuditEventType.GranularAllowed] = new("granular.allowed", AuditSeverity.Information, AuditOutcome.Success, AuditResource.Authorization, "authorize"),
        [SecurityAuditEventType.GranularDenied] = new("granular.denied", AuditSeverity.Warning, AuditOutcome.Denied, AuditResource.Authorization, "authorize"),
        [SecurityAuditEventType.GranularScopeDenied] = new("granular.scope_denied", AuditSeverity.Warning, AuditOutcome.Denied, AuditResource.Authorization, "authorize"),
        [SecurityAuditEventType.GranularExpired] = new("granular.expired", AuditSeverity.Warning, AuditOutcome.Denied, AuditResource.Authorization, "authorize"),
        [SecurityAuditEventType.GranularRevoked] = new("granular.revoked", AuditSeverity.Warning, AuditOutcome.Denied, AuditResource.Authorization, "authorize"),
        [SecurityAuditEventType.GranularSourceFailed] = new("granular.source_failed", AuditSeverity.Warning, AuditOutcome.Failure, AuditResource.Authorization, "authorize"),
        [SecurityAuditEventType.GranularVersionChanged] = new("granular.version_changed", AuditSeverity.Warning, AuditOutcome.Denied, AuditResource.Authorization, "authorize"),
        [SecurityAuditEventType.TenantPersistenceDenied] = new("tenant.persistence.denied", AuditSeverity.Warning, AuditOutcome.Denied, AuditResource.Authorization, "validate"),
        [SecurityAuditEventType.TenantPersistenceIntegrityFailed] = new("tenant.persistence.integrity_failed", AuditSeverity.Warning, AuditOutcome.Failure, AuditResource.Authorization, "write"),
        [SecurityAuditEventType.TenantPersistenceSessionFailed] = new("tenant.persistence.session_failed", AuditSeverity.Critical, AuditOutcome.Failure, AuditResource.Authorization, "configure"),
        [SecurityAuditEventType.TenantPersistenceRead] = new("tenant.persistence.read", AuditSeverity.Information, AuditOutcome.Success, AuditResource.Authorization, "read"),
        [SecurityAuditEventType.TenantPersistenceFailed] = new("tenant.persistence.failed", AuditSeverity.Warning, AuditOutcome.Failure, AuditResource.Authorization, "read"),
        [SecurityAuditEventType.TenantResolved] = new("tenant.resolution.allowed", AuditSeverity.Information, AuditOutcome.Success, AuditResource.Authorization, "resolve"),
        [SecurityAuditEventType.TenantResolutionDenied] = new("tenant.resolution.denied", AuditSeverity.Warning, AuditOutcome.Denied, AuditResource.Authorization, "resolve"),
        [SecurityAuditEventType.TenantResolutionFailed] = new("tenant.resolution.failed", AuditSeverity.Warning, AuditOutcome.Failure, AuditResource.Authorization, "resolve"),
        [SecurityAuditEventType.TenantSelectionInvalid] = new("tenant.selection.invalid", AuditSeverity.Warning, AuditOutcome.Denied, AuditResource.Authorization, "select"),
        [SecurityAuditEventType.TokenValidated] = new("authentication.token.validated", AuditSeverity.Information, AuditOutcome.Success, AuditResource.Authentication, "validate"),
        [SecurityAuditEventType.AuthenticationSucceeded] = new("authentication.succeeded", AuditSeverity.Information, AuditOutcome.Success, AuditResource.Authentication, "authenticate"),
        [SecurityAuditEventType.AuthenticationFailed] = new("authentication.failed", AuditSeverity.Warning, AuditOutcome.Denied, AuditResource.Authentication, "authenticate"),
        [SecurityAuditEventType.TokenRejected] = new("authentication.token.rejected", AuditSeverity.Warning, AuditOutcome.Denied, AuditResource.Authentication, "validate"),
        [SecurityAuditEventType.AuthenticationSessionEnded] = new("authentication.session.ended", AuditSeverity.Information, AuditOutcome.Success, AuditResource.Authentication, "end"),
        [SecurityAuditEventType.AuthorizationGranted] = new("authorization.granted", AuditSeverity.Information, AuditOutcome.Success, AuditResource.Authorization, "authorize"),
        [SecurityAuditEventType.AuthorizationDenied] = new("authorization.denied", AuditSeverity.Warning, AuditOutcome.Denied, AuditResource.Authorization, "authorize"),
        [SecurityAuditEventType.PermissionsChanged] = new("authorization.permissions.changed", AuditSeverity.Warning, AuditOutcome.Success, AuditResource.Authorization, "change"),
        [SecurityAuditEventType.EdgeAuthenticationSucceeded] = new("edge.authentication.succeeded", AuditSeverity.Information, AuditOutcome.Success, AuditResource.Edge, "authenticate"),
        [SecurityAuditEventType.EdgeAuthenticationFailed] = new("edge.authentication.failed", AuditSeverity.Warning, AuditOutcome.Denied, AuditResource.Edge, "authenticate"),
        [SecurityAuditEventType.EdgeIdentityRejected] = new("edge.identity.rejected", AuditSeverity.Warning, AuditOutcome.Denied, AuditResource.Edge, "validate"),
        [SecurityAuditEventType.EdgeSuspended] = new("edge.suspended", AuditSeverity.Warning, AuditOutcome.Success, AuditResource.Edge, "suspend"),
        [SecurityAuditEventType.EdgeRevoked] = new("edge.revoked", AuditSeverity.Warning, AuditOutcome.Success, AuditResource.Edge, "revoke"),
        [SecurityAuditEventType.EdgeCredentialRotated] = new("edge.credential.rotated", AuditSeverity.Warning, AuditOutcome.Success, AuditResource.Edge, "rotate"),
        [SecurityAuditEventType.OfflineGrantIssued] = new("offline.grant.issued", AuditSeverity.Information, AuditOutcome.Success, AuditResource.OfflineGrant, "issue"),
        [SecurityAuditEventType.OfflineGrantRejected] = new("offline.grant.rejected", AuditSeverity.Warning, AuditOutcome.Denied, AuditResource.OfflineGrant, "validate"),
        [SecurityAuditEventType.OfflineAuthenticationSucceeded] = new("offline.authentication.succeeded", AuditSeverity.Information, AuditOutcome.Success, AuditResource.OfflineSession, "authenticate"),
        [SecurityAuditEventType.OfflineAuthenticationFailed] = new("offline.authentication.failed", AuditSeverity.Warning, AuditOutcome.Denied, AuditResource.OfflineSession, "authenticate"),
        [SecurityAuditEventType.OfflineChallengeReplay] = new("offline.challenge.replay_detected", AuditSeverity.Warning, AuditOutcome.Denied, AuditResource.OfflineSession, "consume"),
        [SecurityAuditEventType.OfflineSessionCreated] = new("offline.session.created", AuditSeverity.Information, AuditOutcome.Success, AuditResource.OfflineSession, "create"),
        [SecurityAuditEventType.OfflineSessionExpired] = new("offline.session.expired", AuditSeverity.Information, AuditOutcome.Observed, AuditResource.OfflineSession, "expire"),
        [SecurityAuditEventType.OfflineSessionEnded] = new("offline.session.ended", AuditSeverity.Information, AuditOutcome.Success, AuditResource.OfflineSession, "end"),
        [SecurityAuditEventType.OfflinePermissionDenied] = new("offline.permission.denied", AuditSeverity.Warning, AuditOutcome.Denied, AuditResource.Authorization, "authorize"),
        [SecurityAuditEventType.OfflineClockRegression] = new("offline.clock.regression_detected", AuditSeverity.Critical, AuditOutcome.Denied, AuditResource.Trust, "validate-time"),
        [SecurityAuditEventType.OfflineTrustUpdated] = new("offline.trust.updated", AuditSeverity.Information, AuditOutcome.Success, AuditResource.Trust, "update"),
        [SecurityAuditEventType.OfflineTrustRollback] = new("offline.trust.rollback_rejected", AuditSeverity.Critical, AuditOutcome.Denied, AuditResource.Trust, "update"),
        [SecurityAuditEventType.OfflineRevocationReceived] = new("offline.revocation.received", AuditSeverity.Warning, AuditOutcome.Observed, AuditResource.Trust, "receive"),
        [SecurityAuditEventType.OfflineKeyRotated] = new("offline.key.rotated", AuditSeverity.Warning, AuditOutcome.Observed, AuditResource.Key, "rotate"),
        [SecurityAuditEventType.OfflineConnectivityLost] = new("offline.connectivity.lost", AuditSeverity.Warning, AuditOutcome.Observed, AuditResource.Trust, "connect"),
        [SecurityAuditEventType.OfflineConnectivityRestored] = new("offline.connectivity.restored", AuditSeverity.Information, AuditOutcome.Observed, AuditResource.Trust, "connect"),
        [SecurityAuditEventType.SaleCreated] = new("commercial.sale.created", AuditSeverity.Information, AuditOutcome.Success, AuditResource.Sale, "create"),
        [SecurityAuditEventType.SaleRejected] = new("commercial.sale.rejected", AuditSeverity.Warning, AuditOutcome.Denied, AuditResource.Sale, "create"),
        [SecurityAuditEventType.SaleReplay] = new("commercial.sale.idempotent_replay", AuditSeverity.Information, AuditOutcome.Observed, AuditResource.Sale, "replay"),
        [SecurityAuditEventType.ItemCreated] = new("commercial.item.created", AuditSeverity.Information, AuditOutcome.Success, AuditResource.Item, "create"),
        [SecurityAuditEventType.ItemUpdated] = new("commercial.item.updated", AuditSeverity.Information, AuditOutcome.Success, AuditResource.Item, "update"),
        [SecurityAuditEventType.ItemDeactivated] = new("commercial.item.deactivated", AuditSeverity.Information, AuditOutcome.Success, AuditResource.Item, "deactivate"),
        [SecurityAuditEventType.StockDebited] = new("commercial.stock.debited", AuditSeverity.Information, AuditOutcome.Success, AuditResource.Stock, "debit"),
        [SecurityAuditEventType.AuditIntegrityFailed] = new("audit.integrity.failed", AuditSeverity.Critical, AuditOutcome.Failure, AuditResource.Audit, "verify"),
        [SecurityAuditEventType.AuditStorageFailed] = new("audit.storage.failed", AuditSeverity.Critical, AuditOutcome.Failure, AuditResource.Audit, "append"),
        [SecurityAuditEventType.AuditCapacityExceeded] = new("audit.capacity.exceeded", AuditSeverity.Critical, AuditOutcome.Failure, AuditResource.Audit, "append")
    };
    public static AuditDefinition Get(SecurityAuditEventType type) =>
        Entries.TryGetValue(type, out var value) ? value : throw new ArgumentException("Unknown audit event.");
    public static AuditDefinition? Find(string name) => Entries.Values.SingleOrDefault(x => x.Name == name);
    public static IReadOnlyCollection<AuditDefinition> All => Array.AsReadOnly(Entries.Values.ToArray());
}

// Reserved names only. No policies or grants are registered for these permissions.
public static class AuditPermissionCatalog
{
    public const string Read = "audit.read";
    public const string Export = "audit.export";
    public const string IntegrityVerify = "audit.integrity.verify";
    public const string RetentionManage = "audit.retention.manage";
}

namespace Junina.OfflineSecurity;

public static class OfflineFormat
{
    public const string Issuer = "urn:junina:offline:cloud";
    public const string Audience = "urn:junina:offline:edge";
    public const string Type = "junina-offline-grant+jwt";
    public const string Algorithm = "ES256";
    public const string Read = "lab.operation.read";
    public const string Write = "lab.operation.write";
    public static bool Known(string permission) => permission is Read or Write;
}

public sealed record OfflineLimits
{
    public TimeSpan GrantMaximum { get; init; } = TimeSpan.FromHours(72);
    public TimeSpan SessionMaximum { get; init; } = TimeSpan.FromHours(8);
    public TimeSpan IdleMaximum { get; init; } = TimeSpan.FromMinutes(15);
    public TimeSpan OnlineRefresh { get; init; } = TimeSpan.FromMinutes(15);
    public TimeSpan ClockTolerance { get; init; } = TimeSpan.FromSeconds(30);
    public TimeSpan ChallengeLifetime { get; init; } = TimeSpan.FromMinutes(2);
    public OfflineLimits Checked()
    {
        if (GrantMaximum <= TimeSpan.Zero || SessionMaximum <= TimeSpan.Zero || IdleMaximum <= TimeSpan.Zero ||
            OnlineRefresh <= TimeSpan.Zero || ClockTolerance < TimeSpan.Zero || ChallengeLifetime <= TimeSpan.Zero)
            throw new InvalidOperationException("Invalid offline limits.");
        return this;
    }
}
public sealed record OperatorId(string Issuer, string Subject);
public sealed record ScopeReference(string? Tenant, string? Company, string? Establishment, string? Event);
public sealed record PublicSigningKey(string Kid, string SubjectPublicKeyInfo);
public sealed record LocalOperator(OperatorId Identity, string CredentialId, string PublicKeySpki,
    long AuthorizationVersion, string[] Permissions, bool Revoked, ScopeReference? Scope = null);
public sealed record TrustedState(long Version, DateTimeOffset CloudUtc, Guid EdgeId, bool EdgeActive,
    PublicSigningKey[] Keys, LocalOperator[] Operators, Guid[] RevokedGrants, string[] RevokedKeys);
public sealed record OfflineGrant(Guid GrantId, int FormatVersion, OperatorId Operator, Guid EdgeId,
    string CredentialId, long AuthorizationVersion, string[] Permissions, DateTimeOffset IssuedAt,
    DateTimeOffset NotBefore, DateTimeOffset ExpiresAt, string KeyId, ScopeReference? Scope);
public sealed record LocalChallenge(string Id, string Message, DateTimeOffset ExpiresAt);
public sealed record LocalSession(string Id, OfflineGrant Grant, DateTimeOffset ExpiresAt, DateTimeOffset LastActivity);

public sealed class OfflineDenied(string reason) : Exception(reason) { }

public interface ITrustedStateStore
{
    TrustedState? Read();
    void Apply(TrustedState state);
}
public interface IOfflineSessionStore
{
    void Put(LocalSession session);
    LocalSession? Find(string id);
    bool Touch(string id, DateTimeOffset now, TimeSpan idle, out LocalSession? session);
    void Remove(string id);
    void Clear();
}
public interface IOfflineGrantStore
{
    void Put(string token, OfflineGrant grant);
    string? Find(Guid grantId);
    void Clear();
}
public interface ILocalOperatorVerifier
{
    LocalChallenge Create(string grant, Guid? correlationId = null);
    string Complete(string challengeId, string signature, Guid? correlationId = null);
}

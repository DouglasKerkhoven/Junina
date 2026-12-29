using Junina.SecurityAudit;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.IdentityModel.Tokens;

namespace Junina.OfflineSecurity;

public interface IOfflineAudit { void Write(string eventName, string correlation, string? reason = null); }
public sealed class NullOfflineAudit : IOfflineAudit
{
    public void Write(string eventName, string correlation, string? reason = null) { }
}

public sealed class OfflineRuntime(GrantValidator validator, ITrustedStateStore state, IOfflineGrantStore grants,
    IOfflineSessionStore sessions, TrustedTime clock, OfflineLimits limits, IOfflineAudit audit,
    SecurityAuditRecorder? securityAudit = null) : ILocalOperatorVerifier
{
    private sealed record Pending(string Token, DateTimeOffset Expires, string Message, bool Used);
    private readonly object challengeGate = new();
    private readonly Dictionary<string, Pending> challenges = new(StringComparer.Ordinal);
    private static string RandomId() => Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));
    private void Record(SecurityAuditEventType type, Guid? correlation, AuditReason reason = AuditReason.None, OfflineGrant? grant = null)
    {
        var actor = grant is null ? AuditActor.Anonymous() :
            AuditActor.Offline(grant.Operator.Issuer, grant.Operator.Subject, grant.EdgeId);
        var context = SecurityAuditContext.Create(AuditSource.OfflineSecurity, actor);
        if (correlation is Guid id && id != Guid.Empty) context = context with { CorrelationId = id };
        if (grant is not null) context = context with { ResourceId = grant.GrantId.ToString("D") };
        securityAudit?.TryWrite(type, context, reason);
    }
    private void Log(string name, Guid correlation, string? reason = null)
    {
        try { audit.Write(name, correlation.ToString("N"), reason); } catch (Exception) { }
    }
    public LocalChallenge Create(string grant, Guid? correlationId = null)
    {
        var correlation = correlationId ?? Guid.NewGuid();
        OfflineGrant valid;
        try { valid = validator.Validate(grant); }
        catch (OfflineDenied e)
        {
            Record(SecurityAuditEventType.OfflineGrantRejected, correlation, e.Message == "clock-regression" ? AuditReason.ClockRegression : AuditReason.InvalidGrant);
            if (e.Message == "clock-regression") Record(SecurityAuditEventType.OfflineClockRegression, correlation, AuditReason.ClockRegression);
            Log("grant.rejected", correlation, e.Message);
            throw;
        }
        var now = clock.Now();
        lock (challengeGate)
        {
            foreach (var item in challenges.Where(p => p.Value.Expires <= now).Select(p => p.Key).ToArray()) challenges.Remove(item);
            if (challenges.Count >= 1024) throw new OfflineDenied("challenge-capacity");
            var id = RandomId();
            var expires = now + limits.ChallengeLifetime;
            if (expires > valid.ExpiresAt) expires = valid.ExpiresAt;
            var message = Base64UrlEncoder.Encode(JsonSerializer.SerializeToUtf8Bytes(new
            {
                purpose = "junina-local-proof-v1", challenge = id, nonce = RandomId(), valid.GrantId,
                valid.Operator, valid.EdgeId, valid.CredentialId, expires
            }));
            challenges.Add(id, new(grant, expires, message, false));
            return new(id, message, expires);
        }
    }

    public string Complete(string challengeId, string signature, Guid? correlationId = null)
    {
        var correlation = correlationId ?? Guid.NewGuid();
        try
        {
            Pending pending;
            lock (challengeGate)
            {
                if (!challenges.TryGetValue(challengeId, out var found))
                    throw new OfflineDenied("challenge-expired-or-used");
                if (found.Used)
                {
                    Record(SecurityAuditEventType.OfflineChallengeReplay, correlation, AuditReason.ChallengeUsed);
                    throw new OfflineDenied("challenge-expired-or-used");
                }
                challenges[challengeId] = found with { Used = true };
                pending = found;
            }
            if (clock.Now() >= pending.Expires) throw new OfflineDenied("challenge-expired-or-used");
            var grant = validator.Validate(pending.Token);
            var op = state.Read()!.Operators.Single(o => o.Identity == grant.Operator);
            try
            {
                using var rsa = RSA.Create();
                var bytes = Convert.FromBase64String(op.PublicKeySpki);
                rsa.ImportSubjectPublicKeyInfo(bytes, out var consumed);
                if (consumed != bytes.Length || rsa.KeySize < 2048 ||
                    !rsa.VerifyData(Base64UrlEncoder.DecodeBytes(pending.Message),
                        Base64UrlEncoder.DecodeBytes(signature), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
                    throw new OfflineDenied("invalid-proof");
            }
            catch (OfflineDenied) { throw; }
            catch (Exception) { throw new OfflineDenied("invalid-proof"); }
            var now = clock.Now();
            var end = now + limits.SessionMaximum;
            if (end > grant.ExpiresAt) end = grant.ExpiresAt;
            var session = new LocalSession(RandomId(), grant, end, now);
            grants.Put(pending.Token, grant);
            sessions.Put(session);
            Record(SecurityAuditEventType.OfflineAuthenticationSucceeded, correlation, grant: grant);
            Record(SecurityAuditEventType.OfflineSessionCreated, correlation, grant: grant);
            Log("authentication.approved", correlation);
            return session.Id;
        }
        catch (OfflineDenied e)
        {
            Record(SecurityAuditEventType.OfflineAuthenticationFailed, correlation, AuditReason.InvalidProof);
            Log("authentication.denied", correlation, e.Message);
            throw;
        }
    }

    public OfflineGrant AuthenticateSession(string sessionId, Guid? correlationId = null)
    {
        var correlation = correlationId ?? Guid.NewGuid();
        var session = sessions.Find(sessionId) ?? throw new OfflineDenied("unknown-session");
        try
        {
            var token = grants.Find(session.Grant.GrantId) ?? throw new OfflineDenied("grant-missing");
            var grant = validator.Validate(token);
            var now = clock.Now();
            if (!sessions.Touch(sessionId, now, limits.IdleMaximum, out _))
                throw new OfflineDenied("session-expired");
            return grant;
        }
        catch (OfflineDenied e)
        {
            sessions.Remove(sessionId);
            if (e.Message == "clock-regression")
                Record(SecurityAuditEventType.OfflineClockRegression, correlation, AuditReason.ClockRegression);
            if (e.Message is "invalid-time" or "session-expired")
                Record(SecurityAuditEventType.OfflineSessionExpired, correlation, AuditReason.Expired, session.Grant);
            Log("session.invalidated", correlation, e.Message);
            throw;
        }
    }

    public OfflineGrant Authorize(string sessionId, string permission, Guid? correlationId = null)
    {
        var grant = AuthenticateSession(sessionId, correlationId);
        if (!OfflineFormat.Known(permission) || !grant.Permissions.Contains(permission, StringComparer.Ordinal))
        {
            var correlation = correlationId ?? Guid.NewGuid();
            Record(SecurityAuditEventType.OfflinePermissionDenied, correlation, AuditReason.PermissionDenied, grant);
            Log("permission.denied", correlation);
            throw new OfflineDenied("permission-denied");
        }
        return grant;
    }

    public void End(string sessionId, Guid? correlationId = null)
    {
        var session = sessions.Find(sessionId);
        sessions.Remove(sessionId);
        if (session is not null)
        {
            var correlation = correlationId ?? Guid.NewGuid();
            Record(SecurityAuditEventType.OfflineSessionEnded, correlation, grant: session.Grant);
            Log("session.ended", correlation);
        }
    }
}

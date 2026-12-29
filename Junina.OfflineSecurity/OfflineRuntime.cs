using System.Collections.Concurrent;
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
    IOfflineSessionStore sessions, TrustedTime clock, OfflineLimits limits, IOfflineAudit audit) : ILocalOperatorVerifier
{
    private sealed record Pending(string Token, OfflineGrant Grant, DateTimeOffset Expires, string Message);
    private readonly ConcurrentDictionary<string, Pending> challenges = new(StringComparer.Ordinal);
    private static string RandomId() => Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));

    public LocalChallenge Create(string grant)
    {
        var correlation = Guid.NewGuid().ToString("N");
        try
        {
            var valid = validator.Validate(grant);
            var now = clock.Now();
            foreach (var item in challenges.Where(p => p.Value.Expires <= now)) challenges.TryRemove(item.Key, out _);
            if (challenges.Count >= 1024) throw new OfflineDenied("challenge-capacity");
            var id = RandomId();
            var expires = now + limits.ChallengeLifetime;
            if (expires > valid.ExpiresAt) expires = valid.ExpiresAt;
            var message = Base64UrlEncoder.Encode(JsonSerializer.SerializeToUtf8Bytes(new
            {
                purpose = "junina-local-proof-v1", challenge = id, nonce = RandomId(), valid.GrantId,
                valid.Operator, valid.EdgeId, valid.CredentialId, expires
            }));
            if (!challenges.TryAdd(id, new(grant, valid, expires, message))) throw new OfflineDenied("challenge-collision");
            return new(id, message, expires);
        }
        catch (OfflineDenied e) { audit.Write("grant.rejected", correlation, e.Message); throw; }
    }

    public string Complete(string challengeId, string signature)
    {
        try
        {
            if (!challenges.TryRemove(challengeId, out var pending) || clock.Now() >= pending.Expires)
                throw new OfflineDenied("challenge-expired-or-used");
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
            audit.Write("authentication.approved", grant.GrantId.ToString("N"));
            audit.Write("session.started", grant.GrantId.ToString("N"));
            return session.Id;
        }
        catch (OfflineDenied e) { audit.Write("authentication.denied", Guid.NewGuid().ToString("N"), e.Message); throw; }
    }

    public OfflineGrant Authorize(string sessionId, string permission)
    {
        var session = sessions.Find(sessionId) ?? throw new OfflineDenied("unknown-session");
        try
        {
            var token = grants.Find(session.Grant.GrantId) ?? throw new OfflineDenied("grant-missing");
            var grant = validator.Validate(token);
            var now = clock.Now();
            if (!OfflineFormat.Known(permission) || !grant.Permissions.Contains(permission, StringComparer.Ordinal))
                throw new OfflineDenied("permission-denied");
            if (!sessions.Touch(sessionId, now, limits.IdleMaximum, out _))
            {
                audit.Write("session.expired", grant.GrantId.ToString("N"));
                throw new OfflineDenied("session-expired");
            }
            return grant;
        }
        catch (OfflineDenied e)
        {
            if (e.Message != "permission-denied") sessions.Remove(sessionId);
            if (e.Message == "clock-regression") audit.Write("clock.regression", session.Grant.GrantId.ToString("N"));
            if (e.Message is "invalid-time" or "session-expired") audit.Write("session.expired", session.Grant.GrantId.ToString("N"));
            audit.Write("permission.denied", session.Grant.GrantId.ToString("N"), e.Message);
            throw;
        }
    }

    public void End(string sessionId)
    {
        var session = sessions.Find(sessionId);
        sessions.Remove(sessionId);
        if (session is not null) audit.Write("session.ended", session.Grant.GrantId.ToString("N"));
    }
}

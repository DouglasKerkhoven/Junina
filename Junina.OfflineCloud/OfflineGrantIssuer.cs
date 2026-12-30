using System.IdentityModel.Tokens.Jwt;
using System.Security.Cryptography;
using System.Text.Json;
using Junina.OfflineSecurity;
using Microsoft.IdentityModel.Tokens;

namespace Junina.OfflineCloud;

// This class and all signing keys exist only in the Cloud laboratory process.
public sealed class OfflineGrantIssuer(OfflineLimits limits, TimeProvider time)
{
    private readonly object gate = new();
    private readonly Dictionary<int, ECDsa> keys = new();
    private int current;

    public PublicSigningKey[] Rotate(int version, bool removePrevious)
    {
        lock (gate)
        {
            if (version < current || version < 1) throw new OfflineDenied("key-rollback");
            if (version > current)
            {
                keys.Add(version, ECDsa.Create(ECCurve.NamedCurves.nistP256));
                current = version;
            }
            if (removePrevious)
                foreach (var old in keys.Keys.Where(k => k != current).ToArray())
                { keys[old].Dispose(); keys.Remove(old); }
            return keys.OrderBy(k => k.Key).Select(k => Public(k.Value)).ToArray();
        }
    }

    private static PublicSigningKey Public(ECDsa key)
    {
        var spki = key.ExportSubjectPublicKeyInfo();
        return new(Base64UrlEncoder.Encode(SHA256.HashData(spki)), Convert.ToBase64String(spki));
    }

    // Inputs are server-resolved authorization state and a validated human identity.
    public string Issue(OperatorId identity, TrustedState state)
    {
        lock (gate)
        {
            if (!state.EdgeActive || state.EdgeId == Guid.Empty || !keys.TryGetValue(current, out var key))
                throw new OfflineDenied("issuance-denied");
            var op = state.Operators.SingleOrDefault(o => o.Identity == identity);
            if (op is null || op.Revoked || op.AuthorizationVersion < 1 ||
                op.Permissions.Length == 0 || op.Permissions.Any(p => !OfflineFormat.Known(p)))
                throw new OfflineDenied("issuance-denied");
            var pub = Public(key);
            if (state.RevokedKeys.Contains(pub.Kid, StringComparer.Ordinal)) throw new OfflineDenied("key-revoked");
            var now = time.GetUtcNow();
            var lifetime = TimeSpan.FromHours(1);
            if (lifetime > limits.GrantMaximum) lifetime = limits.GrantMaximum;
            var payload = new JwtPayload
            {
                ["iss"] = OfflineFormat.Issuer, ["aud"] = OfflineFormat.Audience,
                ["jti"] = Guid.NewGuid().ToString("D"), ["fmt"] = 1,
                ["iat"] = now.ToUnixTimeSeconds(), ["nbf"] = now.ToUnixTimeSeconds(),
                ["exp"] = (now + lifetime).ToUnixTimeSeconds(),
                ["operator_iss"] = identity.Issuer, ["operator_sub"] = identity.Subject,
                ["edge_id"] = state.EdgeId.ToString("D"), ["credential_id"] = op.CredentialId,
                ["auth_version"] = op.AuthorizationVersion, ["permissions"] = op.Permissions,
                ["scope"] = op.Scope is null ? null : new Dictionary<string, object?>
                { ["Tenant"] = op.Scope.Tenant, ["Company"] = op.Scope.Company,
                  ["Establishment"] = op.Scope.Establishment, ["Event"] = op.Scope.Event }
            };
            var credentials = new SigningCredentials(new ECDsaSecurityKey(key) { KeyId = pub.Kid }, SecurityAlgorithms.EcdsaSha256);
            var header = new JwtHeader(credentials) { ["typ"] = OfflineFormat.Type };
            return new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(header, payload));
        }
    }
}

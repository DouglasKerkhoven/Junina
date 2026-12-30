using System.IdentityModel.Tokens.Jwt;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.IdentityModel.Tokens;

namespace Junina.OfflineSecurity;

public sealed class GrantValidator(ITrustedStateStore store, TrustedTime clock, OfflineLimits limits, Guid localEdge)
{
    public OfflineGrant Validate(string token)
    {
        try { return ValidateCore(token); }
        catch (OfflineDenied) { throw; }
        catch (Exception) { throw new OfflineDenied("invalid-grant"); }
    }

    private OfflineGrant ValidateCore(string token)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 16384) throw new OfflineDenied("invalid-grant");
        var state = store.Read() ?? throw new OfflineDenied("no-trust");
        var now = clock.Now();
        if (state.EdgeId != localEdge || !state.EdgeActive) throw new OfflineDenied("edge-denied");
        var parts = token.Split('.');
        if (parts.Length != 3) throw new OfflineDenied("invalid-grant");
        using var header = JsonDocument.Parse(Base64UrlEncoder.DecodeBytes(parts[0]));
        EnsureUnique(header.RootElement);
        if (header.RootElement.EnumerateObject().Any(p => p.Name is not ("alg" or "typ" or "kid")) ||
            header.RootElement.GetProperty("alg").GetString() != OfflineFormat.Algorithm ||
            header.RootElement.GetProperty("typ").GetString() != OfflineFormat.Type)
            throw new OfflineDenied("invalid-header");
        var kid = header.RootElement.GetProperty("kid").GetString() ?? "";
        if (state.RevokedKeys.Contains(kid, StringComparer.Ordinal)) throw new OfflineDenied("key-revoked");
        var key = state.Keys.SingleOrDefault(k => k.Kid == kid) ?? throw new OfflineDenied("unknown-key");
        using var ec = ECDsa.Create();
        ec.ImportSubjectPublicKeyInfo(Convert.FromBase64String(key.SubjectPublicKeyInfo), out var consumed);
        if (consumed != Convert.FromBase64String(key.SubjectPublicKeyInfo).Length || ec.KeySize != 256 ||
            ec.ExportParameters(false).Curve.Oid.Value != "1.2.840.10045.3.1.7")
            throw new OfflineDenied("invalid-key");
        var handler = new JwtSecurityTokenHandler { MapInboundClaims = false, MaximumTokenSizeInBytes = 16384 };
        handler.ValidateToken(token, new TokenValidationParameters
        {
            ValidateIssuer = true, ValidIssuer = OfflineFormat.Issuer,
            ValidateAudience = true, ValidAudience = OfflineFormat.Audience,
            ValidateIssuerSigningKey = true, IssuerSigningKey = new ECDsaSecurityKey(ec) { KeyId = kid },
            CryptoProviderFactory = new CryptoProviderFactory { CacheSignatureProviders = false },
            RequireSignedTokens = true, TryAllIssuerSigningKeys = false,
            ValidAlgorithms = new[] { SecurityAlgorithms.EcdsaSha256 },
            ValidTypes = new[] { OfflineFormat.Type },
            // Time is checked below with the trusted local clock.
            ValidateLifetime = false
        }, out _);
        using var payload = JsonDocument.Parse(Base64UrlEncoder.DecodeBytes(parts[1]));
        var p = payload.RootElement;
        EnsureUnique(p);
        if (p.GetProperty("iss").GetString() != OfflineFormat.Issuer ||
            p.GetProperty("aud").GetString() != OfflineFormat.Audience ||
            p.GetProperty("fmt").GetInt32() != 1) throw new OfflineDenied("invalid-format");
        var issued = DateTimeOffset.FromUnixTimeSeconds(p.GetProperty("iat").GetInt64());
        var start = DateTimeOffset.FromUnixTimeSeconds(p.GetProperty("nbf").GetInt64());
        var expires = DateTimeOffset.FromUnixTimeSeconds(p.GetProperty("exp").GetInt64());
        if (issued > now + limits.ClockTolerance || start > now + limits.ClockTolerance ||
            expires <= now || start < issued - limits.ClockTolerance || expires <= start || expires <= issued ||
            expires - issued > limits.GrantMaximum)
            throw new OfflineDenied("invalid-time");
        var id = Guid.Parse(p.GetProperty("jti").GetString()!);
        var edge = Guid.Parse(p.GetProperty("edge_id").GetString()!);
        var identity = new OperatorId(p.GetProperty("operator_iss").GetString()!,
            p.GetProperty("operator_sub").GetString()!);
        var credential = p.GetProperty("credential_id").GetString()!;
        var version = p.GetProperty("auth_version").GetInt64();
        var permissions = p.GetProperty("permissions").EnumerateArray().Select(x => x.GetString()!).ToArray();
        if (id == Guid.Empty || edge != localEdge || state.RevokedGrants.Contains(id) ||
            permissions.Length == 0 || permissions.Distinct(StringComparer.Ordinal).Count() != permissions.Length ||
            permissions.Any(x => !OfflineFormat.Known(x)))
            throw new OfflineDenied("grant-denied");
        var op = state.Operators.SingleOrDefault(o => o.Identity == identity);
        if (op is null || op.Revoked || op.CredentialId != credential || op.AuthorizationVersion != version ||
            permissions.Any(x => !op.Permissions.Contains(x, StringComparer.Ordinal)))
            throw new OfflineDenied("operator-denied");
        ScopeReference? scope = p.TryGetProperty("scope", out var sc) && sc.ValueKind != JsonValueKind.Null
            ? sc.Deserialize<ScopeReference>() : null;
        if (scope != op.Scope) throw new OfflineDenied("scope-denied");
        return new(id, 1, identity, edge, credential, version, permissions, issued, start, expires, kid, scope);
    }

    private static void EnsureUnique(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var p in element.EnumerateObject())
            {
                if (!names.Add(p.Name)) throw new OfflineDenied("duplicate-field");
                EnsureUnique(p.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (var item in element.EnumerateArray()) EnsureUnique(item);
    }
}

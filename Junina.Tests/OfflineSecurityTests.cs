using System.IdentityModel.Tokens.Jwt;
using System.Security.Cryptography;
using Junina.OfflineCloud;
using Junina.OfflineSecurity;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Junina.Tests;

public sealed class OfflineSecurityTests
{
    private sealed class TestTime : TimeProvider
    {
        private DateTimeOffset utc = DateTimeOffset.FromUnixTimeSeconds(1800000000);
        private long ticks;
        public override DateTimeOffset GetUtcNow() => utc;
        public override long GetTimestamp() => ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public void Advance(TimeSpan amount) { utc += amount; ticks += amount.Ticks; }
        public void ShiftWall(TimeSpan amount) { utc += amount; }
    }

    private sealed class Fixture : IDisposable
    {
        public readonly TestTime Time = new();
        public readonly OfflineLimits Limits = new();
        public readonly RSA OperatorKey = RSA.Create(2048);
        public readonly ECDsa SigningKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        public readonly MemoryOfflineStore Store = new();
        public readonly TrustedTime Clock;
        public readonly GrantValidator Validator;
        public readonly OfflineRuntime Runtime;
        public readonly OfflineGrantIssuer Issuer;
        public readonly OperatorId Operator = new("https://synthetic.test", "operator-a");
        public readonly Guid Edge = Guid.Parse("10000000-0000-4000-8000-000000000002");
        public readonly string Kid;
        public TrustedState State { get; private set; }
        public Fixture()
        {
            Clock = new(Time, Limits);
            Issuer = new(Limits, Time);
            var pub = SigningKey.ExportSubjectPublicKeyInfo();
            Kid = Base64UrlEncoder.Encode(SHA256.HashData(pub));
            var credential = Convert.ToBase64String(OperatorKey.ExportSubjectPublicKeyInfo());
            State = new(1, Time.GetUtcNow(), Edge, true,
                [new(Kid, Convert.ToBase64String(pub))],
                [new(Operator, "credential-a", credential, 1, [OfflineFormat.Read], false)], [], []);
            Store.Apply(State);
            Clock.Anchor(State.CloudUtc);
            Validator = new(Store, Clock, Limits, Edge);
            Runtime = new(Validator, Store, Store, Store, Clock, Limits, new NullOfflineAudit());
        }
        public string Token(Action<JwtPayload>? change = null, Action<JwtHeader>? headerChange = null)
        {
            var original = new JwtSecurityTokenHandler().ReadJwtToken(IssuerToken());
            var payload = original.Payload;
            change?.Invoke(payload);
            var header = new JwtHeader(new SigningCredentials(new ECDsaSecurityKey(SigningKey) { KeyId = Kid },
                SecurityAlgorithms.EcdsaSha256)) { ["typ"] = OfflineFormat.Type };
            headerChange?.Invoke(header);
            return new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(header, payload));
        }
        private string IssuerToken()
        {
            Issuer.Rotate(1, false);
            return Issuer.Issue(Operator, State);
        }
        public void Apply(TrustedState next)
        {
            Store.Apply(next);
            State = next;
            Clock.Anchor(next.CloudUtc);
        }
        public string Sign(LocalChallenge challenge, RSA? key = null) =>
            Base64UrlEncoder.Encode((key ?? OperatorKey).SignData(Base64UrlEncoder.DecodeBytes(challenge.Message),
                HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
        public string Login()
        {
            var challenge = Runtime.Create(Token());
            return Runtime.Complete(challenge.Id, Sign(challenge));
        }
        public void Dispose() { OperatorKey.Dispose(); SigningKey.Dispose(); }
    }

    [Fact] public void ValidGrantRequiresIndependentProof()
    {
        using var f = new Fixture();
        var token = f.Token();
        Assert.Equal(f.Operator, f.Validator.Validate(token).Operator);
        Assert.Throws<OfflineDenied>(() => f.Runtime.Authorize(token, OfflineFormat.Read));
        var ch = f.Runtime.Create(token);
        Assert.Throws<OfflineDenied>(() => f.Runtime.Complete(ch.Id, "bad"));
        Assert.Throws<OfflineDenied>(() => f.Runtime.Complete(ch.Id, f.Sign(ch)));
        var session = f.Login();
        Assert.Equal(f.Operator, f.Runtime.Authorize(session, OfflineFormat.Read).Operator);
        Assert.Throws<OfflineDenied>(() => f.Runtime.Authorize(session, OfflineFormat.Write));
        Assert.Equal(f.Operator, f.Runtime.Authorize(session, OfflineFormat.Read).Operator);
        f.Runtime.End(session);
        Assert.Throws<OfflineDenied>(() => f.Runtime.Authorize(session, OfflineFormat.Read));
    }

    [Theory]
    [InlineData("iss")] [InlineData("aud")] [InlineData("fmt")] [InlineData("edge_id")]
    [InlineData("operator_iss")] [InlineData("operator_sub")] [InlineData("credential_id")]
    [InlineData("auth_version")] [InlineData("permissions")] [InlineData("exp")]
    [InlineData("nbf")] [InlineData("iat")] [InlineData("maximum")]
    public void RejectsInvalidSignedClaims(string field)
    {
        using var f = new Fixture();
        var now = f.Time.GetUtcNow().ToUnixTimeSeconds();
        var token = f.Token(p =>
        {
            switch (field)
            {
                case "iss": case "aud": case "operator_iss": case "operator_sub": case "credential_id":
                    p[field] = "wrong"; break;
                case "fmt": case "auth_version": p[field] = 999; break;
                case "edge_id": p[field] = Guid.NewGuid().ToString(); break;
                case "permissions": p[field] = new[] { OfflineFormat.Write }; break;
                case "exp": p[field] = now - 1; break;
                case "nbf": case "iat": p[field] = now + 300; break;
                case "maximum": p["exp"] = now + (long)TimeSpan.FromHours(73).TotalSeconds; break;
            }
        });
        Assert.Throws<OfflineDenied>(() => f.Validator.Validate(token));
    }

    [Theory] [InlineData("alg")] [InlineData("typ")] [InlineData("kid")] [InlineData("jku")]
    public void RejectsUntrustedHeaders(string field)
    {
        using var f = new Fixture();
        var token = f.Token(headerChange: h => h[field] = "untrusted");
        Assert.Throws<OfflineDenied>(() => f.Validator.Validate(token));
    }

    [Fact] public void RejectsTamperingAndWrongProof()
    {
        using var f = new Fixture();
        var parts = f.Token().Split('.');
        var sig = Base64UrlEncoder.DecodeBytes(parts[2]);
        sig[0] ^= 1;
        parts[2] = Base64UrlEncoder.Encode(sig);
        Assert.Throws<OfflineDenied>(() => f.Validator.Validate(string.Join(".", parts)));
        using var other = RSA.Create(2048);
        var ch = f.Runtime.Create(f.Token());
        Assert.Throws<OfflineDenied>(() => f.Runtime.Complete(ch.Id, f.Sign(ch, other)));
    }

    [Fact] public async Task ChallengeCanBeConsumedOnlyOnceUnderConcurrency()
    {
        using var f = new Fixture();
        var ch = f.Runtime.Create(f.Token());
        var proof = f.Sign(ch);
        var attempts = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
        {
            try { f.Runtime.Complete(ch.Id, proof); return true; }
            catch (OfflineDenied) { return false; }
        })));
        Assert.Single(attempts, x => x);
    }

    [Fact] public void ExpiredChallengeAndIdleSessionAreDenied()
    {
        using var f = new Fixture();
        var ch = f.Runtime.Create(f.Token());
        var proof = f.Sign(ch);
        f.Time.Advance(f.Limits.ChallengeLifetime + TimeSpan.FromSeconds(1));
        Assert.Throws<OfflineDenied>(() => f.Runtime.Complete(ch.Id, proof));
        var session = f.Login();
        f.Time.Advance(f.Limits.IdleMaximum + TimeSpan.FromSeconds(1));
        Assert.Throws<OfflineDenied>(() => f.Runtime.Authorize(session, OfflineFormat.Read));
    }

    [Fact] public void AbsoluteSessionAndGrantExpiryAreEnforced()
    {
        using var f = new Fixture();
        var token = f.Token();
        var session = f.Login();
        for (int i = 0; i < 4; i++)
        {
            f.Time.Advance(TimeSpan.FromMinutes(14));
            f.Runtime.Authorize(session, OfflineFormat.Read);
        }
        f.Time.Advance(TimeSpan.FromMinutes(5));
        Assert.Throws<OfflineDenied>(() => f.Validator.Validate(token));
        Assert.Throws<OfflineDenied>(() => f.Runtime.Authorize(session, OfflineFormat.Read));
    }

    [Theory] [InlineData("operator")] [InlineData("edge")] [InlineData("grant")] [InlineData("version")]
    public void NewAuthorizationStateInvalidatesSessions(string change)
    {
        using var f = new Fixture();
        var token = f.Token();
        var grant = f.Validator.Validate(token);
        var session = f.Login();
        var next = f.State with { Version = 2 };
        next = change switch
        {
            "operator" => next with { Operators = [next.Operators[0] with { Revoked = true }] },
            "edge" => next with { EdgeActive = false },
            "grant" => next with { RevokedGrants = [grant.GrantId] },
            _ => next with { Operators = [next.Operators[0] with { AuthorizationVersion = 2 }] }
        };
        f.Apply(next);
        Assert.Throws<OfflineDenied>(() => f.Validator.Validate(token));
        Assert.Throws<OfflineDenied>(() => f.Runtime.Authorize(session, OfflineFormat.Read));
    }

    [Fact] public void RejectsRollbackAndEquivocation()
    {
        using var f = new Fixture();
        var old = f.State;
        f.Apply(old with { Version = 2, EdgeActive = false });
        Assert.Throws<OfflineDenied>(() => f.Store.Apply(old));
        Assert.Throws<OfflineDenied>(() => f.Store.Apply(f.State with { EdgeActive = true }));
    }

    [Fact] public void ClockRegressionAndRestartFailClosed()
    {
        using var f = new Fixture();
        var token = f.Token();
        f.Time.Advance(TimeSpan.FromMinutes(2));
        f.Clock.Now();
        f.Time.ShiftWall(TimeSpan.FromMinutes(-5));
        Assert.Throws<OfflineDenied>(() => f.Validator.Validate(token));
        var freshClock = new TrustedTime(f.Time, f.Limits);
        Assert.Throws<OfflineDenied>(() => freshClock.Now());
        var freshStore = new MemoryOfflineStore();
        Assert.Null(freshStore.Read());
        Assert.Null(freshStore.Find("old-session"));
    }

    [Fact] public void KeyRotationAllowsTransitionAndRemoval()
    {
        using var f = new Fixture();
        var token = f.Token();
        using var next = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var pub = next.ExportSubjectPublicKeyInfo();
        var key = new PublicSigningKey(Base64UrlEncoder.Encode(SHA256.HashData(pub)), Convert.ToBase64String(pub));
        f.Apply(f.State with { Version = 2, Keys = [f.State.Keys[0], key] });
        f.Validator.Validate(token);
        f.Apply(f.State with { Version = 3, Keys = [key] });
        Assert.Throws<OfflineDenied>(() => f.Validator.Validate(token));
    }

    [Fact] public void CloudIssuedGrantValidatesWithPublicKeyOnly()
    {
        using var f = new Fixture();
        var keys = f.Issuer.Rotate(1, false);
        f.Apply(f.State with { Version = 2, Keys = keys });
        var token = f.Issuer.Issue(f.Operator, f.State);
        var grant = f.Validator.Validate(token);
        Assert.Equal(f.Operator, grant.Operator);
        Assert.Equal(keys[0].Kid, grant.KeyId);
        var challenge = f.Runtime.Create(token);
        var session = f.Runtime.Complete(challenge.Id, f.Sign(challenge));
        Assert.Equal(grant.GrantId, f.Runtime.Authorize(session, OfflineFormat.Read).GrantId);
    }

    [Fact] public void OperatorsCannotUseEachOthersProofsOrPermissions()
    {
        using var f = new Fixture();
        using var otherKey = RSA.Create(2048);
        var other = new LocalOperator(new(f.Operator.Issuer, "operator-b"), "credential-b",
            Convert.ToBase64String(otherKey.ExportSubjectPublicKeyInfo()), 1, [OfflineFormat.Write], false);
        f.Apply(f.State with { Version = 2, Operators = [f.State.Operators[0], other] });
        var ch = f.Runtime.Create(f.Token());
        Assert.Throws<OfflineDenied>(() => f.Runtime.Complete(ch.Id, f.Sign(ch, otherKey)));
        var session = f.Login();
        Assert.Throws<OfflineDenied>(() => f.Runtime.Authorize(session, OfflineFormat.Write));
        Assert.Equal(f.Operator, f.Runtime.Authorize(session, OfflineFormat.Read).Operator);
    }

    [Fact] public void IssuerRejectsRevokedAndUnknownOperators()
    {
        using var f = new Fixture();
        f.Issuer.Rotate(1, false);
        Assert.Throws<OfflineDenied>(() => f.Issuer.Issue(new("other", "unknown"), f.State));
        Assert.Throws<OfflineDenied>(() => f.Issuer.Issue(f.Operator, f.State with { EdgeActive = false }));
        Assert.Throws<OfflineDenied>(() => f.Issuer.Issue(f.Operator,
            f.State with { Operators = [f.State.Operators[0] with { Revoked = true }] }));
    }

    [Fact] public void StorageFailureDeniesValidation()
    {
        using var f = new Fixture();
        var validator = new GrantValidator(new BrokenStore(), f.Clock, f.Limits, f.Edge);
        Assert.Throws<OfflineDenied>(() => validator.Validate(f.Token()));
    }
    private sealed class BrokenStore : ITrustedStateStore
    {
        public TrustedState? Read() => throw new IOException();
        public void Apply(TrustedState state) => throw new IOException();
    }
}

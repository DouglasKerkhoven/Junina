using System.Security.Claims;
using Junina.TenantPersistence;
using curitibano.microservico.junina.Security;
using curitibano.microservico.junina.Security.Granular;
using curitibano.microservico.junina.Security.Tenancy;
using Xunit;

namespace Junina.Tests;

public sealed class GranularAuthorizationTests
{
    private static Guid G(int n) => Guid.Parse($"00000000-0000-4000-8000-{n:000000000000}");
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-01-01T00:00:00Z");
    private sealed class Clock : TimeProvider { public override DateTimeOffset GetUtcNow() => Now; }
    private sealed class Accessor(TenantContext context) : ITenantContextAccessor { public TenantContext? Current { get; set; } = context; }
    private sealed class Membership(TenantContext context) : ITenantContextResolver
    {
        public TenantResolution Result = new(TenantResolutionStatus.Resolved, context);
        public Task<TenantResolution> ResolveAsync(ClaimsPrincipal p, TenantId id, Guid correlation, CancellationToken ct) => Task.FromResult(Result);
        public Task<IReadOnlyList<TenantLink>> ListAsync(ClaimsPrincipal p, CancellationToken ct) => throw new NotSupportedException();
    }
    private sealed class Source(AuthorizationSnapshot snapshot) : IAuthorizationSource
    {
        public AuthorizationSnapshot? Snapshot = snapshot;
        public bool Failed;
        public ValueTask<AuthorizationSnapshot?> ReadAsync(AuthenticatedIdentity identity, TenantContext tenant, CancellationToken ct) =>
            Failed ? ValueTask.FromException<AuthorizationSnapshot?>(new IOException()) : ValueTask.FromResult(Snapshot);
    }
    private sealed class Fixture
    {
        public AuthenticatedIdentity Identity = new("https://issuer.test", "subject-a");
        public ClaimsPrincipal User => new(new ClaimsIdentity([new("iss", Identity.Issuer), new("sub", Identity.Subject)], "test"));
        public TenantContext Context;
        public Accessor Access;
        public Membership Membership;
        public Source Source;
        public GranularEvaluator Engine;
        public ResourceDescriptor Product = new(LabResourceKind.Product, G(9), G(1), G(2), null, null);
        public Fixture()
        {
            Context = new(new(G(1)), Identity, G(3), MembershipStatus.Active, 1, G(4));
            Access = new(Context); Membership = new(Context);
            Source = new(new(Identity, G(1), G(3), new(1),
                [new(G(1), G(3), "CompanyAdministrator", new(LabResourceKind.Company, G(2)), Now.AddDays(-1), Now.AddDays(1), false)], []));
            Engine = new(Access, Membership, Source, new Clock());
        }
        public Task<AuthorizationDecision> Decide(string permission = "product.read", ResourceDescriptor? resource = null, ClaimsPrincipal? user = null) =>
            Engine.EvaluateAsync(user ?? User, new(permission, resource ?? Product), default);
        public void Role(string role) => Source.Snapshot = Source.Snapshot! with { Assignments = [
            Source.Snapshot!.Assignments[0] with { Role = role }] };
    }

    [Fact] public async Task ExplicitRoleAndActualScopeAreRequired()
    {
        var f = new Fixture();
        Assert.True((await f.Decide()).Allowed);
        Assert.False((await f.Decide(resource: f.Product with { CompanyId = G(22) })).Allowed);
        Assert.False((await f.Decide(resource: f.Product with { TenantId = G(11) })).Allowed);
        Assert.False((await f.Decide("unknown")).Allowed);
        Assert.False((await f.Decide("product.update")).Allowed);
        f.Role("PlatformAdministrator"); Assert.False((await f.Decide()).Allowed);
        f.Role("Auditor"); Assert.True((await f.Decide()).Allowed);
        Assert.False((await f.Decide("product.create", new(LabResourceKind.Company, G(2), G(1), G(2), null, null))).Allowed);
    }

    [Theory]
    [InlineData("identity")] [InlineData("context")] [InlineData("revoked")] [InlineData("expired")]
    [InlineData("future")] [InlineData("suspended")] [InlineData("source")] [InlineData("version")]
    [InlineData("membership")] [InlineData("deny")] [InlineData("missing")] [InlineData("unknown-role")]
    public async Task FailsClosed(string scenario)
    {
        var f = new Fixture(); var snapshot = f.Source.Snapshot!; var assignment = snapshot.Assignments[0];
        ClaimsPrincipal? user = null;
        switch (scenario) {
            case "identity": user = new(new ClaimsIdentity()); break;
            case "context": f.Access.Current = null; break;
            case "revoked": f.Source.Snapshot = snapshot with { Assignments = [assignment with { Revoked = true }] }; break;
            case "expired": f.Source.Snapshot = snapshot with { Assignments = [assignment with { ExpiresAt = Now }] }; break;
            case "future": f.Source.Snapshot = snapshot with { Assignments = [assignment with { NotBefore = Now.AddHours(1) }] }; break;
            case "suspended": f.Membership.Result = new(TenantResolutionStatus.Denied); break;
            case "source": f.Source.Failed = true; break;
            case "version": f.Source.Snapshot = snapshot with { Version = new(2) }; break;
            case "membership": f.Membership.Result = new(TenantResolutionStatus.Resolved, f.Context with { MembershipId = G(33) }); break;
            case "deny": f.Source.Snapshot = snapshot with { Grants = [new(G(1), G(3), "product.read",
                new(LabResourceKind.Company, G(2)), Now.AddDays(-1), Now.AddDays(1), false, true)] }; break;
            case "missing": f.Source.Snapshot = null; break;
            case "unknown-role": f.Role("unknown"); break;
        }
        Assert.False((await f.Decide(user: user)).Allowed);
    }

    [Fact] public async Task MultipleRolesAndExplicitInheritanceRespectHierarchy()
    {
        var f = new Fixture(); var snapshot = f.Source.Snapshot!; var a = snapshot.Assignments[0];
        f.Source.Snapshot = snapshot with { Assignments = [a with { Role = "PlatformAdministrator" },
            a with { Role = "EventSupervisor", Scope = new(LabResourceKind.Event, G(7)) }] };
        var e = new ResourceDescriptor(LabResourceKind.Event, G(7), G(1), G(2), G(6), G(7));
        Assert.True((await f.Decide("event.read", e)).Allowed);
        Assert.False((await f.Decide("event.read", e with { Id = G(8), EventId = G(8) })).Allowed);
        Assert.False((await f.Decide()).Allowed);
        f.Source.Snapshot = snapshot with { Assignments = [a with { Role = "TenantAdministrator",
            Scope = new(LabResourceKind.Tenant, G(1)) }] };
        Assert.True((await f.Decide()).Allowed);
        Assert.False((await f.Decide(resource: f.Product with { TenantId = G(11) })).Allowed);
    }

    [Fact] public async Task RevocationAndVersionAreRecheckedWithoutCache()
    {
        var f = new Fixture(); Assert.True((await f.Decide()).Allowed);
        var snapshot = f.Source.Snapshot!;
        f.Source.Snapshot = snapshot with { Assignments = [snapshot.Assignments[0] with { Revoked = true }] };
        Assert.Equal(DecisionReason.Revoked, (await f.Decide()).Reason);
        f.Source.Snapshot = snapshot;
        f.Membership.Result = new(TenantResolutionStatus.Resolved, f.Context with { AuthorizationVersion = 2 });
        Assert.Equal(DecisionReason.Version, (await f.Decide()).Reason);
    }

    [Fact] public async Task ConcurrentDecisionsDoNotShareIdentityOrTenant()
    {
        var f = new Fixture();
        var decisions = await Task.WhenAll(Enumerable.Range(0, 40).Select(i =>
            f.Decide(resource: i % 2 == 0 ? f.Product : f.Product with { TenantId = G(11) })));
        Assert.Equal(20, decisions.Count(d => d.Allowed));
    }

    [Fact] public async Task FileSourceRejectsDuplicateOrCorruptAssignments()
    {
        var f = new Fixture();
        var path = Path.Combine(Path.GetTempPath(), "junina-granular-test-" + Guid.NewGuid().ToString("N") + ".json");
        try {
            var options = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web) {
                Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
            };
            var row = f.Source.Snapshot!;
            using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
                await System.Text.Json.JsonSerializer.SerializeAsync(file, new[] { row }, options);
            var source = new HomologationAuthorizationSource(path);
            Assert.Equal(row.Version, (await source.ReadAsync(f.Identity, f.Context, default))!.Version);
            await File.WriteAllTextAsync(path, System.Text.Json.JsonSerializer.Serialize(new[] { row, row }, options));
            await Assert.ThrowsAsync<InvalidDataException>(async () => await source.ReadAsync(f.Identity, f.Context, default));
            await File.WriteAllTextAsync(path, "{");
            await Assert.ThrowsAnyAsync<System.Text.Json.JsonException>(async () => await source.ReadAsync(f.Identity, f.Context, default));
        } finally { if (File.Exists(path)) File.Delete(path); }
    }
}

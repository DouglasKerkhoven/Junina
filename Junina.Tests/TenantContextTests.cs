using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using curitibano.microservico.junina.Security;
using curitibano.microservico.junina.Security.Tenancy;
using Junina.SecurityAudit;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace curitibano.microservico.junina.Tests;

public sealed class TenantContextTests
{
    private static readonly Guid A = Guid.Parse("01900000-0000-7000-8000-000000000001");
    private static readonly Guid B = Guid.Parse("01900000-0000-7000-8000-000000000002");
    private static readonly Guid C = Guid.Parse("01900000-0000-7000-8000-000000000003");
    private const string Issuer = "https://issuer.test";
    private static TenantLink Link(Guid tenant, string subject, MembershipStatus membership = MembershipStatus.Active,
        TenantStatus state = TenantStatus.Active, string issuer = Issuer, int version = 1) =>
        new(new(new(tenant), "Lab " + tenant, state),
            new(Guid.NewGuid(), new(tenant), new(issuer, subject), membership, version));

    private sealed class Store : ITenantMembershipStore
    {
        public volatile TenantLink[] Links = [
            Link(A, "a"), Link(B, "b"), Link(A, "admin"), Link(A, "both"), Link(B, "both"),
            Link(A, "suspended", MembershipStatus.Suspended), Link(A, "revoked", MembershipStatus.Revoked),
            Link(C, "tenant-suspended", state: TenantStatus.Suspended)
        ];
        public volatile bool Fail;
        public ValueTask<IReadOnlyList<TenantLink>> ListAsync(AuthenticatedIdentity identity, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (Fail) throw new IOException("private infrastructure detail");
            // Deliberately return unfiltered data to test the resolver's trust boundary.
            return ValueTask.FromResult<IReadOnlyList<TenantLink>>(Links);
        }
    }

    private static async Task<HttpResponseMessage> Send(HttpClient client, string token, params string[] ids)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/tenants/context");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (ids.Length > 0) request.Headers.TryAddWithoutValidation("X-Tenant-Id", ids);
        return await client.SendAsync(request);
    }

    [Fact]
    public async Task ListsOnlyOwnActiveLinksAndValidatesEveryRequest()
    {
        var store = new Store();
        using var factory = new ApiAuthenticationTests.AuthFactory(tenantStore: store);
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/tenants/me");
        request.Headers.Authorization = new("Bearer", factory.Token(subject: "both"));
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var choices = await response.Content.ReadFromJsonAsync<TenantChoice[]>();
        Assert.Equal(new[] { A, B }, choices!.Select(x => x.TenantId));
        using var selected = await Send(client, factory.Token(subject: "both"), A.ToString());
        Assert.Equal(HttpStatusCode.OK, selected.StatusCode);
        var context = await selected.Content.ReadFromJsonAsync<TenantContextResponse>();
        Assert.Equal(A, context!.TenantId);
        Assert.NotEqual(Guid.Empty, context.CorrelationId);
        store.Links = store.Links.Select(x => x.Membership.Identity.Subject == "both" && x.Tenant.Id.Value == A
            ? x with { Membership = x.Membership with { Status = MembershipStatus.Revoked } } : x).ToArray();
        using var revoked = await Send(client, factory.Token(subject: "both"), A.ToString());
        Assert.Equal(HttpStatusCode.Forbidden, revoked.StatusCode);
        using var other = await Send(client, factory.Token(subject: "both"), B.ToString());
        Assert.Equal(HttpStatusCode.OK, other.StatusCode);
    }

    [Theory]
    [InlineData("a", 2)] [InlineData("admin", 2)] [InlineData("none", 1)]
    [InlineData("suspended", 1)] [InlineData("revoked", 1)] [InlineData("tenant-suspended", 3)]
    public async Task RejectsOtherMissingAndInactiveMemberships(string subject, int target)
    {
        using var factory = new ApiAuthenticationTests.AuthFactory(tenantStore: new Store());
        using var client = factory.CreateClient();
        using var response = await Send(client, factory.Token(subject: subject), (target == 1 ? A : target == 2 ? B : C).ToString());
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData("")] [InlineData("invalid")] [InlineData("00000000-0000-0000-0000-000000000000")]
    [InlineData("01900000-0000-7000-8000-000000000001,01900000-0000-7000-8000-000000000002")]
    public async Task RejectsInvalidSelection(string id)
    {
        using var factory = new ApiAuthenticationTests.AuthFactory(tenantStore: new Store());
        using var client = factory.CreateClient();
        using var response = await Send(client, factory.Token(subject: "a"), id);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task RequiresOneHeaderAndRejectsConflictingQuery()
    {
        using var factory = new ApiAuthenticationTests.AuthFactory(tenantStore: new Store());
        using var client = factory.CreateClient();
        var token = factory.Token(subject: "a");
        using var missing = await Send(client, token);
        using var duplicate = await Send(client, token, A.ToString(), B.ToString());
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/tenants/context?tenantId=" + B);
        request.Headers.Authorization = new("Bearer", token);
        request.Headers.Add("X-Tenant-Id", A.ToString());
        using var conflict = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.BadRequest, conflict.StatusCode);
    }

    [Fact]
    public async Task HumanAuthenticationIsRequired()
    {
        using var factory = new ApiAuthenticationTests.AuthFactory(tenantStore: new Store());
        using var client = factory.CreateClient();
        using var missing = await client.GetAsync("/api/tenants/me");
        Assert.Equal(HttpStatusCode.Unauthorized, missing.StatusCode);
        foreach (var token in new[] { "invalid-token", factory.Token("issuer", subject: "a"),
            factory.Token(subject: "a", client: "junina-edge-a", audience: "junina-edge"),
            factory.Token(subject: "a", audience: "offline-grant") })
        {
            using var response = await Send(client, token, A.ToString());
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
    }

    [Fact]
    public async Task SourceFailureSuspensionAndVersionChangeAreRechecked()
    {
        var store = new Store();
        using var factory = new ApiAuthenticationTests.AuthFactory(tenantStore: store);
        using var client = factory.CreateClient();
        var token = factory.Token(subject: "a");
        using var initial = await Send(client, token, A.ToString());
        Assert.Equal(HttpStatusCode.OK, initial.StatusCode);
        store.Links = store.Links.Select(x => x.Membership.Identity.Subject == "a"
            ? x with { Membership = x.Membership with { AuthorizationVersion = 2 } } : x).ToArray();
        using var changed = await Send(client, token, A.ToString());
        Assert.Equal(2, (await changed.Content.ReadFromJsonAsync<TenantContextResponse>())!.AuthorizationVersion);
        store.Links = store.Links.Select(x => x.Membership.Identity.Subject == "a"
            ? x with { Tenant = x.Tenant with { Status = TenantStatus.Suspended } } : x).ToArray();
        using var suspended = await Send(client, token, A.ToString());
        Assert.Equal(HttpStatusCode.Forbidden, suspended.StatusCode);
        store.Fail = true;
        using var unavailable = await Send(client, token, A.ToString());
        Assert.Equal(HttpStatusCode.ServiceUnavailable, unavailable.StatusCode);
    }

    [Fact]
    public async Task ConcurrentRequestsDoNotShareContext()
    {
        using var factory = new ApiAuthenticationTests.AuthFactory(tenantStore: new Store());
        using var client = factory.CreateClient();
        var tokenA = factory.Token(subject: "a");
        var tokenB = factory.Token(subject: "b");
        await Task.WhenAll(Enumerable.Range(0, 12).Select(async i =>
        {
            var id = i % 2 == 0 ? A : B;
            using var response = await Send(client, i % 2 == 0 ? tokenA : tokenB, id.ToString());
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(id, (await response.Content.ReadFromJsonAsync<TenantContextResponse>())!.TenantId);
            using var denied = await Send(client, i % 2 == 0 ? tokenA : tokenB, (id == A ? B : A).ToString());
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        }));
    }

    [Fact]
    public async Task ResolverChecksIssuerAndDoesNotTrustStoreFiltering()
    {
        var store = new Store { Links = [Link(A, "a", issuer: "https://other.test")] };
        var identity = new ClaimsPrincipal(new ClaimsIdentity([new("iss", Issuer), new("sub", "a")], "test"));
        var resolver = new TenantContextResolver(store);
        Assert.Empty(await resolver.ListAsync(identity, default));
        Assert.Equal(TenantResolutionStatus.Denied, (await resolver.ResolveAsync(identity, new(A), Guid.NewGuid(), default)).Status);
        Assert.Equal(TenantResolutionStatus.Denied, (await resolver.ResolveAsync(new ClaimsPrincipal(), new(A), Guid.NewGuid(), default)).Status);
    }

    [Fact]
    public void LabCannotBeEnabledOutsideHomologation()
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = "Production" });
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["TenantLab:Enabled"] = "true" }).Build();
        Assert.False(TenantRegistration.Enabled(config, builder.Environment));
        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddTenantLab(config, builder.Environment));
    }

    [Fact]
    public async Task LabFileIsReReadAndInvalidDocumentsFailClosed()
    {
        var directory = Directory.CreateTempSubdirectory("junina-tenant-test-");
        try
        {
            var path = Path.Combine(directory.FullName, "memberships.json");
            var membership = Guid.NewGuid();
            var document = new
            {
                tenants = new[] { new { id = A, name = "A", status = "Active" } },
                memberships = new[] { new { id = membership, tenantId = A, issuer = Issuer,
                    subject = "a", status = "Active", authorizationVersion = 1 } }
            };
            await File.WriteAllTextAsync(path, JsonSerializer.Serialize(document));
            var resolver = new TenantContextResolver(new HomologationTenantStore(path));
            var principal = new ClaimsPrincipal(new ClaimsIdentity([new("iss", Issuer), new("sub", "a")], "test"));
            Assert.Equal(TenantResolutionStatus.Resolved, (await resolver.ResolveAsync(principal, new(A), Guid.NewGuid(), default)).Status);
            await File.WriteAllTextAsync(path, "{invalid");
            Assert.Equal(TenantResolutionStatus.Unavailable, (await resolver.ResolveAsync(principal, new(A), Guid.NewGuid(), default)).Status);
            File.Delete(path);
            Assert.Equal(TenantResolutionStatus.Unavailable, (await resolver.ResolveAsync(principal, new(A), Guid.NewGuid(), default)).Status);
        }
        finally { directory.Delete(recursive: true); }
    }

    [Fact]
    public async Task AuditNeverRecordsTokenOrUnvalidatedTenant()
    {
        var audit = new MemorySecurityAuditStore(new AuditLimits());
        using var factory = new ApiAuthenticationTests.AuthFactory(auditStore: audit, tenantStore: new Store());
        using var client = factory.CreateClient();
        var token = factory.Token(subject: "a", email: "private@example.test");
        using var denied = await Send(client, token, B.ToString());
        using var allowed = await Send(client, token, A.ToString());
        var events = audit.Snapshot();
        Assert.Contains(events, x => x.EventType == "tenant.resolution.allowed" && x.ResourceId == A.ToString());
        Assert.Contains(events, x => x.EventType == "tenant.resolution.denied" && x.ResourceId is null);
        var serialized = JsonSerializer.Serialize(events);
        Assert.DoesNotContain(token, serialized);
        Assert.DoesNotContain("private@example.test", serialized);
        Assert.DoesNotContain(B.ToString(), serialized);
    }
}


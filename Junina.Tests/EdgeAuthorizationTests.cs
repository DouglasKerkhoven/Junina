using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using curitibano.microservico.junina.Security;
using Xunit;

namespace curitibano.microservico.junina.Tests;

public sealed class EdgeAuthorizationTests
{
    private const string Issuer = "https://issuer.test";
    private const string ClientId = "device-a";
    private const string Subject = "device-subject";

    private sealed class Registry : IEdgeRegistry
    {
        public EdgeDeviceState State { get; set; } = EdgeDeviceState.Active;
        public bool Broken { get; set; }
        public bool Registered { get; set; } = true;
        public HashSet<string> Permissions { get; } = new(StringComparer.Ordinal)
            { EdgePermissions.IdentityRead, EdgePermissions.HeartbeatWrite };
        public ValueTask<EdgeRegistration?> ResolveAsync(EdgeIdentity identity, CancellationToken cancellationToken = default)
        {
            if (Broken) throw new InvalidOperationException();
            if (!Registered || identity != new EdgeIdentity(Issuer, Subject, ClientId))
                return ValueTask.FromResult<EdgeRegistration?>(null);
            var now = DateTimeOffset.UtcNow;
            var device = new EdgeDevice(Guid.Parse("10000000-0000-4000-8000-000000000001"), Issuer, Subject,
                ClientId, State, now.AddDays(-1), State == EdgeDeviceState.PendingActivation ? null : now.AddHours(-1),
                State == EdgeDeviceState.Revoked ? now : null, 1, null);
            return ValueTask.FromResult<EdgeRegistration?>(new(device, Permissions));
        }
    }

    private static HttpClient Client(ApiAuthenticationTests.AuthFactory factory, string client = ClientId,
        string subject = Subject, string audience = "junina-edge", string? failure = null)
    {
        var http = factory.CreateClient();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            factory.Token(failure, subject, client: client, audience: audience));
        return http;
    }

    [Fact]
    public async Task ActiveDeviceUsesOnlyItsRegisteredPermissions()
    {
        var registry = new Registry();
        using var factory = new ApiAuthenticationTests.AuthFactory(edgeRegistry: registry);
        using var device = Client(factory);
        using var me = await device.GetAsync("/api/edge/me");
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        Assert.Equal("no-store", me.Headers.CacheControl?.ToString());
        using var heartbeat = await device.PostAsJsonAsync("/api/edge/heartbeat", new { edgeId = "spoof" });
        Assert.Equal(HttpStatusCode.OK, heartbeat.StatusCode);
        registry.Permissions.Remove(EdgePermissions.HeartbeatWrite);
        using var denied = await device.PostAsync("/api/edge/heartbeat", null);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        using var commercial = await device.GetAsync("/api/item");
        Assert.Equal(HttpStatusCode.Unauthorized, commercial.StatusCode);
    }

    [Theory]
    [InlineData(EdgeDeviceState.PendingActivation)]
    [InlineData(EdgeDeviceState.Suspended)]
    [InlineData(EdgeDeviceState.Revoked)]
    public async Task InactiveDeviceCannotUsePreviouslyIssuedToken(EdgeDeviceState state)
    {
        var registry = new Registry();
        using var factory = new ApiAuthenticationTests.AuthFactory(edgeRegistry: registry);
        using var device = Client(factory);
        using var before = await device.GetAsync("/api/edge/me");
        Assert.Equal(HttpStatusCode.OK, before.StatusCode);
        registry.State = state;
        using var after = await device.GetAsync("/api/edge/me");
        using var heartbeat = await device.PostAsync("/api/edge/heartbeat", null);
        Assert.Equal(HttpStatusCode.Forbidden, after.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, heartbeat.StatusCode);
    }

    [Theory]
    [InlineData("expired")]
    [InlineData("signature")]
    [InlineData("issuer")]
    [InlineData("audience")]
    [InlineData("id-token")]
    public async Task InvalidAccessTokensAreRejected(string failure)
    {
        using var factory = new ApiAuthenticationTests.AuthFactory(edgeRegistry: new Registry());
        using var device = Client(factory, failure: failure);
        using var response = await device.GetAsync("/api/edge/me");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task HumanDeviceAndUnknownIdentitiesCannotImpersonateEachOther()
    {
        var registry = new Registry();
        using var factory = new ApiAuthenticationTests.AuthFactory(edgeRegistry: registry);
        using var human = Client(factory, "test-human", Subject);
        using var humanResponse = await human.GetAsync("/api/edge/me");
        Assert.Equal(HttpStatusCode.Unauthorized, humanResponse.StatusCode);
        using var deviceAsHuman = Client(factory, ClientId, "test-user", "junina-api");
        using var commercial = await deviceAsHuman.GetAsync("/api/item");
        Assert.Equal(HttpStatusCode.Unauthorized, commercial.StatusCode);
        using var impostor = Client(factory, "device-b", Subject);
        impostor.DefaultRequestHeaders.Add("X-Edge-Id", "10000000-0000-4000-8000-000000000001");
        using var denied = await impostor.GetAsync("/api/edge/me?clientId=device-a");
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        registry.Registered = false;
        using var unknown = Client(factory);
        using var missing = await unknown.GetAsync("/api/edge/me");
        Assert.Equal(HttpStatusCode.Forbidden, missing.StatusCode);
        registry.Broken = true;
        using var broken = await unknown.GetAsync("/api/edge/me");
        Assert.Equal(HttpStatusCode.Forbidden, broken.StatusCode);
    }

    [Fact]
    public async Task AnonymousIsChallenged()
    {
        using var factory = new ApiAuthenticationTests.AuthFactory();
        using var http = factory.CreateClient();
        using var response = await http.GetAsync("/api/edge/me");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using curitibano.microservico.junina.Domain.Entity;
using curitibano.microservico.junina.Infra;
using curitibano.microservico.junina.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace curitibano.microservico.junina.Tests;

public sealed class AuthorizationTests
{
    private const string Issuer = "https://issuer.test";
    private sealed class Grants : IPermissionResolver
    {
        public Dictionary<AuthenticatedIdentity, string> Profiles { get; } = new()
        {
            [new(Issuer, "operator")] = "Operador",
            [new(Issuer, "supervisor")] = "Supervisor",
            [new(Issuer, "admin")] = "Administrador"
        };
        public bool Broken { get; set; }
        public ValueTask<IReadOnlySet<string>> ResolveAsync(AuthenticatedIdentity identity, CancellationToken cancellationToken = default)
        {
            if (Broken) throw new InvalidOperationException("test failure");
            return ValueTask.FromResult<IReadOnlySet<string>>(Profiles.TryGetValue(identity, out var profile)
                ? PermissionCatalog.Profile(profile)!.ToHashSet(StringComparer.Ordinal)
                : new HashSet<string>(StringComparer.Ordinal));
        }
    }

    private static HttpClient Client(ApiAuthenticationTests.AuthFactory factory, string subject, string? email = null)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.Token(subject: subject, email: email));
        return client;
    }

    [Theory]
    [InlineData("operator", PermissionCatalog.ItemsRead, true)]
    [InlineData("operator", PermissionCatalog.SalesCreate, true)]
    [InlineData("operator", PermissionCatalog.ItemsCreate, false)]
    [InlineData("operator", PermissionCatalog.ReportsRead, false)]
    [InlineData("supervisor", PermissionCatalog.ItemsCreate, true)]
    [InlineData("supervisor", PermissionCatalog.ItemsUpdate, true)]
    [InlineData("supervisor", PermissionCatalog.ReportsRead, true)]
    [InlineData("supervisor", PermissionCatalog.ItemsDeactivate, false)]
    [InlineData("admin", PermissionCatalog.ItemsDeactivate, true)]
    [InlineData("unknown", PermissionCatalog.ItemsRead, false)]
    [InlineData("admin", PermissionCatalog.PermissionsManage, false)]
    public async Task ProfilesUseExplicitPolicies(string subject, string permission, bool allowed)
    {
        using var factory = new ApiAuthenticationTests.AuthFactory(new Grants());
        var principal = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("iss", Issuer), new Claim("sub", subject) }, "test"));
        var authorization = factory.Services.GetRequiredService<IAuthorizationService>();
        // The authorization service evaluates the same requirements used by endpoint policies.
        var result = await authorization.AuthorizeAsync(principal, null, new[] { new PermissionRequirement(permission) });
        Assert.Equal(allowed, result.Succeeded);
    }

    [Fact]
    public async Task CommercialEndpointsHaveExplicitPolicies()
    {
        using var factory = new ApiAuthenticationTests.AuthFactory();
        var endpoints = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>().Where(e => e.Metadata.GetMetadata<ControllerActionDescriptor>() is not null).ToArray();
        Assert.Equal(12, endpoints.Length);
        foreach (var endpoint in endpoints)
        {
            var policies = endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Select(a => a.Policy).ToArray();
            Assert.Single(policies);
            var isEdge = endpoint.Metadata.GetMetadata<ControllerActionDescriptor>()!.ControllerTypeInfo.AsType()
                == typeof(curitibano.microservico.junina.Controllers.EdgeController);
            Assert.True(isEdge
                ? policies[0] is EdgePermissions.IdentityRead or EdgePermissions.HeartbeatWrite
                : policies[0] == PermissionCatalog.IdentityPolicy
                    || (policies[0] is string permission && PermissionCatalog.IsCommercial(permission)),
                $"Missing explicit policy: {endpoint.RoutePattern.RawText}");
            Assert.Null(endpoint.Metadata.GetMetadata<Microsoft.AspNetCore.Authorization.IAllowAnonymous>());
        }
    }

    [Theory]
    [InlineData("GET", "/api/item")]
    [InlineData("GET", "/api/item/id/1")]
    [InlineData("POST", "/api/item")]
    [InlineData("PATCH", "/api/item/id/1")]
    [InlineData("DELETE", "/api/item/id/1")]
    [InlineData("PATCH", "/api/item/baixa")]
    [InlineData("POST", "/api/vendas")]
    [InlineData("GET", "/api/vendas")]
    [InlineData("GET", "/api/vendas/inicio/2025-01-01/fim/2025-01-31")]
    public async Task NoGrantsCannotBypassWithHeadersOrBody(string method, string path)
    {
        using var factory = new ApiAuthenticationTests.AuthFactory(new Grants());
        using var client = Client(factory, "unknown", "admin@example.test");
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        request.Headers.Add("X-User-Id", "admin");
        request.Headers.Add("X-Role", "Administrador");
        request.Content = JsonContent.Create(new { role = "Administrador", subject = "admin" });
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task IdentityEndpointReturnsOnlyOwnGrantsAndResolverFailureDenies()
    {
        var grants = new Grants();
        using var factory = new ApiAuthenticationTests.AuthFactory(grants);
        using var unknown = Client(factory, "unknown", "admin@example.test");
        using var response = await unknown.GetAsync("/api/me/permissions?subject=admin");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Empty(json.RootElement.GetProperty("permissions").EnumerateArray());
        grants.Broken = true;
        using var denied = await unknown.GetAsync("/api/item");
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        using var unavailable = await unknown.GetAsync("/api/me/permissions");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, unavailable.StatusCode);
    }

    [Fact]
    public async Task RevokedAndForeignIdentityCannotReplayOrChangeStock()
    {
        var grants = new Grants();
        using var factory = new ApiAuthenticationTests.AuthFactory(grants);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<JuninaDbContext>();
            await db.Database.EnsureCreatedAsync();
            db.Itens.Add(new Item { Id = 1, Descricao = "Synthetic", Valor = 5, Quantidade = 10, Ativo = true });
            await db.SaveChangesAsync();
        }
        using var operatorClient = Client(factory, "operator");
        using var other = Client(factory, "supervisor");
        var key = Guid.NewGuid();
        async Task<HttpResponseMessage> Sell(HttpClient client)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/vendas");
            request.Headers.Add("Idempotency-Key", key.ToString("D"));
            request.Content = JsonContent.Create(new { formaId = 2, itens = new[] { new { itemId = 1, quantidade = 2 } } });
            return await client.SendAsync(request);
        }
        using var first = await Sell(operatorClient);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        grants.Profiles.Remove(new(Issuer, "operator"));
        using var revoked = await Sell(operatorClient);
        Assert.Equal(HttpStatusCode.Forbidden, revoked.StatusCode);
        using var foreign = await Sell(other);
        Assert.Equal(HttpStatusCode.Conflict, foreign.StatusCode);
        grants.Profiles[new(Issuer, "operator")] = "Operador";
        using var replay = await Sell(operatorClient);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Equal(await first.Content.ReadAsStringAsync(), await replay.Content.ReadAsStringAsync());
        using var check = factory.Services.CreateScope();
        var context = check.ServiceProvider.GetRequiredService<JuninaDbContext>();
        Assert.Equal(8, (await context.Itens.SingleAsync()).Quantidade);
        Assert.Equal(1, await context.Venda.CountAsync());
        Assert.Equal(1, await context.IdempotencyRecords.CountAsync());
    }

    [Fact]
    public async Task DeniedSalesAndLegacyRouteLeaveNoRecords()
    {
        using var factory = new ApiAuthenticationTests.AuthFactory(new Grants());
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<JuninaDbContext>();
            await db.Database.EnsureCreatedAsync();
            db.Itens.Add(new Item { Id = 1, Descricao = "Synthetic", Valor = 5, Quantidade = 10, Ativo = true });
            await db.SaveChangesAsync();
        }
        using var client = Client(factory, "unknown");
        using var sale = await client.PostAsJsonAsync("/api/vendas", new { formaId = 2, itens = new[] { new { itemId = 1, quantidade = 1 } } });
        using var legacy = await client.PatchAsJsonAsync("/api/item/baixa", new { itemId = 1, qtdVendida = 1, formaId = 2 });
        Assert.Equal(HttpStatusCode.Forbidden, sale.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, legacy.StatusCode);
        using var check = factory.Services.CreateScope();
        var db2 = check.ServiceProvider.GetRequiredService<JuninaDbContext>();
        Assert.Equal(10, (await db2.Itens.SingleAsync()).Quantidade);
        Assert.Empty(await db2.Venda.ToListAsync());
        Assert.Empty(await db2.IdempotencyRecords.ToListAsync());
    }

    [Fact]
    public async Task IdentityUsesIssuerAndSubjectOnly()
    {
        static ClaimsPrincipal Principal(string issuer, string subject, string email) =>
            new(new ClaimsIdentity(new[] { new Claim("iss", issuer), new Claim("sub", subject), new Claim("email", email),
                new Claim("role", "Administrador") }, "validated"));
        Assert.Equal(AuthenticatedIdentity.From(Principal(Issuer, "operator", "one")),
            AuthenticatedIdentity.From(Principal(Issuer, "operator", "two")));
        Assert.NotEqual(AuthenticatedIdentity.From(Principal(Issuer, "operator", "same")),
            AuthenticatedIdentity.From(Principal(Issuer, "unknown", "same")));
        Assert.NotEqual(AuthenticatedIdentity.From(Principal(Issuer, "operator", "same")),
            AuthenticatedIdentity.From(Principal("https://other.test", "operator", "same")));
        var resolver = new Grants();
        Assert.Empty(await resolver.ResolveAsync(new("https://other.test", "operator")));
    }
}

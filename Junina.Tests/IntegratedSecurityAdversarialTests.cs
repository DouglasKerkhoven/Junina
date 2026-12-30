using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using curitibano.microservico.junina.Infra;
using curitibano.microservico.junina.Security;
using Junina.SecurityAudit;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace curitibano.microservico.junina.Tests;

public sealed class IntegratedSecurityAdversarialTests
{
    [Fact]
    public async Task UnauthenticatedRequestsCannotSaturateAuthorizationOrExposeBusinessData()
    {
        var store = new MemorySecurityAuditStore(new AuditLimits { MaxEvents = 4 });
        using var factory = new ApiAuthenticationTests.AuthFactory(auditStore: store);
        using var client = factory.CreateClient();
        for (var i = 0; i < 12; i++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "/api/item");
            request.Headers.Add("X-User-Id", "admin");
            request.Headers.Add("X-Correlation-Id", "forged");
            using var response = await client.SendAsync(request);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.NotEqual("forged", response.Headers.GetValues("X-Correlation-Id").Single());
        }
        Assert.Equal(4, store.Snapshot().Count);
        Assert.True(AuditIntegrity.Verify(store.Snapshot(), store.Checkpoint()));
        Assert.True(factory.Services.GetRequiredService<SecurityAuditRecorder>().FailureCount > 0);
    }

    [Fact]
    public async Task DefaultAndFallbackPoliciesDenyEvenAuthenticatedIdentities()
    {
        using var factory = new ApiAuthenticationTests.AuthFactory();
        var provider = factory.Services.GetRequiredService<IAuthorizationPolicyProvider>();
        var authorization = factory.Services.GetRequiredService<IAuthorizationService>();
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("iss", "https://issuer.test"), new Claim("sub", "test-user")], "test"));
        var policies = new[] { await provider.GetDefaultPolicyAsync(), await provider.GetFallbackPolicyAsync() };
        foreach (var policy in policies)
        {
            Assert.NotNull(policy);
            Assert.False((await authorization.AuthorizeAsync(principal, null, policy.Requirements)).Succeeded);
        }
    }

    [Fact]
    public async Task RouteIdCannotBeReplacedByBodyAndMissingItemsReturnNotFound()
    {
        using var factory = new ApiAuthenticationTests.AuthFactory();
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.Token());
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<JuninaDbContext>();
            await db.Database.EnsureCreatedAsync();
        }
        using var mismatch = await client.PatchAsJsonAsync("/api/item/id/1",
            new { id = 2, descricao = "synthetic", valor = 1, quantidade = 1 });
        Assert.Equal(HttpStatusCode.BadRequest, mismatch.StatusCode);
        using var missing = await client.PatchAsJsonAsync("/api/item/id/1",
            new { id = 1, descricao = "synthetic", valor = 1, quantidade = 1 });
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Theory]
    [InlineData("wrong-client")]
    [InlineData("wrong-audience")]
    [InlineData("wrong-issuer")]
    public async Task TokenFromAnotherTrustDomainIsRejected(string scenario)
    {
        using var factory = new ApiAuthenticationTests.AuthFactory();
        using var client = factory.CreateClient();
        var token = scenario switch
        {
            "wrong-client" => factory.Token(client: "untrusted-client"),
            "wrong-audience" => factory.Token(audience: "another-api"),
            _ => factory.Token(issuer: "https://other.test")
        };
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await client.GetAsync("/api/item");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task MissingIdempotencyKeyCannotCreateSale()
    {
        using var factory = new ApiAuthenticationTests.AuthFactory();
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.Token());
        using (var scope = factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<JuninaDbContext>().Database.EnsureCreatedAsync();
        using var response = await client.PostAsJsonAsync("/api/vendas",
            new { formaId = 2, itens = new[] { new { itemId = 1, quantidade = 1 } } });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var check = factory.Services.CreateScope();
        var db = check.ServiceProvider.GetRequiredService<JuninaDbContext>();
        Assert.False(await db.Venda.AnyAsync());
        Assert.False(await db.IdempotencyRecords.AnyAsync());
    }
}

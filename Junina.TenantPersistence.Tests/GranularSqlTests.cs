using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using curitibano.microservico.junina.Security;
using curitibano.microservico.junina.Security.Tenancy;
using curitibano.microservico.junina.Security.Granular;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using Xunit;
using ApiProgram = curitibano.microservico.junina.Program;

namespace Junina.TenantPersistence.Tests;

public sealed class GranularSqlTests
{
    private sealed class Memberships(Seed a, Seed b) : ITenantMembershipStore
    {
        public volatile bool Revoked;
        public readonly Guid AId = Guid.NewGuid(), BId = Guid.NewGuid();
        public ValueTask<IReadOnlyList<TenantLink>> ListAsync(AuthenticatedIdentity identity, CancellationToken ct)
        {
            if (identity.Issuer != "https://issuer.test" || identity.Subject != "human") return ValueTask.FromResult<IReadOnlyList<TenantLink>>([]);
            TenantLink Make(Seed s, Guid id) => new(new(new(s.Tenant), "synthetic", TenantStatus.Active),
                new(id, new(s.Tenant), identity, Revoked ? MembershipStatus.Revoked : MembershipStatus.Active, 1));
            return ValueTask.FromResult<IReadOnlyList<TenantLink>>([Make(a, AId), Make(b, BId)]);
        }
    }
    private sealed class Source(Seed a, Seed b, Memberships memberships) : IAuthorizationSource
    {
        public volatile bool Revoked, Fail;
        public int RevokeOnRead;
        private int reads;
        public ValueTask<AuthorizationSnapshot?> ReadAsync(AuthenticatedIdentity identity, TenantContext tenant, CancellationToken ct)
        {
            if (Fail) throw new IOException();
            var count = Interlocked.Increment(ref reads);
            var seed = tenant.TenantId.Value == a.Tenant ? a : b;
            var member = seed == a ? memberships.AId : memberships.BId;
            var assignment = new RoleAssignment(seed.Tenant, member, "CompanyAdministrator",
                new(LabResourceKind.Company, seed.Company), DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1),
                Revoked || (RevokeOnRead != 0 && count >= RevokeOnRead));
            return ValueTask.FromResult<AuthorizationSnapshot?>(new(identity, seed.Tenant, member, new(1), [assignment], []));
        }
        public void RevokeDuringNextCommit() => RevokeOnRead = Volatile.Read(ref reads) + 2;
    }
    private sealed class Resources(LabDatabase lab, ITenantContextAccessor tenant) : IGranularResources, IDisposable
    {
        private readonly TenantLabDbContext db = lab.Context(tenant.Current!.TenantId.Value);
        public async Task<ResourceDescriptor?> DescribeAsync(LabResourceKind kind, Guid id, CancellationToken ct) =>
            await db.DescribeAsync(kind, id, ct) is { } r ? ResourceDescriptor.From(r) : null;
        public async Task<IReadOnlyList<ResourceDescriptor>> ScopesAsync(CancellationToken ct) =>
            (await db.ListScopesAsync(ct)).Select(ResourceDescriptor.From).ToArray();
        public async Task<IReadOnlyList<Product>> ProductsAsync(CancellationToken ct) => await db.ListProductsAsync(ct);
        public Task<Guid?> CreateProductAsync(Guid company, string sku, Func<CancellationToken, Task<bool>> revalidate, CancellationToken ct) =>
            db.CreateProductAsync(company, sku, revalidate, ct);
        public void Dispose() => db.Dispose();
    }
    private sealed class Factory(LabDatabase lab, Memberships memberships, Source source) : WebApplicationFactory<ApiProgram>
    {
        private readonly RSA key = RSA.Create(2048);
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Homologation");
            builder.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string, string?> {
                ["TenantLab:Enabled"] = "true", ["TenantLab:Path"] = Path.Combine(Path.GetTempPath(), "unused-granular.json"),
                ["AuthorizationLab:Enabled"] = "true", ["AuthorizationLab:SourcePath"] = Path.Combine(Path.GetTempPath(), "unused-auth.json"),
                ["AuthorizationLab:DatabasePath"] = Path.Combine(Path.GetTempPath(), $"junina-auth-lab-{Guid.NewGuid():N}.sqlite"),
                ["ConnectionStrings:Junina"] = "Data Source=:memory:;Foreign Keys=True"
            }));
            builder.ConfigureServices((context, services) => {
                services.AddTenantLab(context.Configuration, context.HostingEnvironment);
                services.AddGranularLab(context.Configuration, context.HostingEnvironment);
                services.RemoveAll<ITenantMembershipStore>(); services.AddSingleton<ITenantMembershipStore>(memberships);
                services.RemoveAll<IAuthorizationSource>(); services.AddSingleton<IAuthorizationSource>(source);
                services.RemoveAll<IGranularResources>();
                services.AddScoped<IGranularResources>(s => new Resources(lab, s.GetRequiredService<ITenantContextAccessor>()));
                services.Configure<HumanClientOptions>(o => o.ClientIds = ["lab-human"]);
                services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, o => {
                    o.Authority = ""; o.MetadataAddress = "";
                    o.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(
                        new OpenIdConnectConfiguration { Issuer = "https://issuer.test" });
                    o.Events.OnMessageReceived = _ => Task.CompletedTask;
                    o.Events.OnTokenValidated = ApiSecurity.ValidateHumanClient;
                    o.TokenValidationParameters = new TokenValidationParameters {
                        ValidateIssuer = true, ValidIssuer = "https://issuer.test", ValidateAudience = true, ValidAudience = "junina-api",
                        ValidateLifetime = true, RequireExpirationTime = true, ValidateIssuerSigningKey = true,
                        IssuerSigningKey = new RsaSecurityKey(key), RequireSignedTokens = true, ValidTypes = ["at+jwt"], ClockSkew = TimeSpan.Zero
                    };
                });
            });
        }
        public string Token(string audience = "junina-api")
        {
            var now = DateTime.UtcNow;
            var jwt = new JwtSecurityToken("https://issuer.test", audience,
                [new Claim("sub", "human"), new Claim("azp", "lab-human")], now.AddMinutes(-1), now.AddMinutes(5),
                new SigningCredentials(new RsaSecurityKey(key), SecurityAlgorithms.RsaSha256));
            jwt.Header["typ"] = "at+jwt";
            return new JwtSecurityTokenHandler().WriteToken(jwt);
        }
        protected override void Dispose(bool disposing) { base.Dispose(disposing); if (disposing) key.Dispose(); }
    }
    [SqlFact] public async Task RealSqlResourceAuthorizationAndCommitRevalidation()
    {
        await using var lab = await LabDatabase.Create(true);
        var a = await Fixtures.SeedTenant(lab); var b = await Fixtures.SeedTenant(lab);
        var memberships = new Memberships(a, b); var source = new Source(a, b, memberships);
        using var factory = new Factory(lab, memberships, source); using var client = factory.CreateClient();
        async Task<HttpResponseMessage> Send(HttpMethod method, string path, Guid tenant, object? body = null, string? token = null)
        {
            using var req = new HttpRequestMessage(method, "/api/lab/authorization" + path);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token ?? factory.Token());
            req.Headers.Add("X-Tenant-Id", tenant.ToString("D"));
            if (body is not null) req.Content = JsonContent.Create(body);
            return await client.SendAsync(req);
        }
        using var ok = await Send(HttpMethod.Get, $"/resources/Product/{a.Product}", a.Tenant);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        using var scopes = await Send(HttpMethod.Get, "/scopes", a.Tenant);
        Assert.Equal(HttpStatusCode.OK, scopes.StatusCode);
        var scopeText = await scopes.Content.ReadAsStringAsync();
        Assert.Contains(a.Company.ToString(), scopeText);
        Assert.DoesNotContain(a.OtherCompany.ToString(), scopeText);
        Assert.DoesNotContain(b.Company.ToString(), scopeText);
        using var effective = await Send(HttpMethod.Get, $"/permissions/Product/{a.Product}", a.Tenant);
        Assert.Equal(HttpStatusCode.OK, effective.StatusCode);
        Assert.Contains("product.read", await effective.Content.ReadAsStringAsync());
        using var sibling = await Send(HttpMethod.Get, $"/resources/Product/{a.OtherProduct}", a.Tenant);
        Assert.Equal(HttpStatusCode.NotFound, sibling.StatusCode);
        using var cross = await Send(HttpMethod.Get, $"/resources/Product/{b.Product}", a.Tenant);
        Assert.Equal(HttpStatusCode.NotFound, cross.StatusCode);
        using var bOk = await Send(HttpMethod.Get, $"/resources/Product/{b.Product}", b.Tenant);
        Assert.Equal(HttpStatusCode.OK, bOk.StatusCode);
        using var device = await Send(HttpMethod.Get, "/scopes", a.Tenant, token: factory.Token("junina-edge"));
        Assert.Equal(HttpStatusCode.Unauthorized, device.StatusCode);
        using var created = await Send(HttpMethod.Post, $"/companies/{a.Company}/products", a.Tenant, new { sku = "created" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        using var denied = await Send(HttpMethod.Post, $"/companies/{a.OtherCompany}/products", a.Tenant, new { sku = "denied" });
        Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);
        source.RevokeDuringNextCommit();
        using var revoked = await Send(HttpMethod.Post, $"/companies/{a.Company}/products", a.Tenant, new { sku = "rolled-back" });
        Assert.Equal(HttpStatusCode.NotFound, revoked.StatusCode);
        using (var check = lab.Context(a.Tenant)) {
            var products = await check.ListProductsAsync();
            Assert.Contains(products, p => p.Sku == "created");
            Assert.DoesNotContain(products, p => p.Sku is "denied" or "rolled-back");
        }
        source.Fail = true;
        using var unavailable = await Send(HttpMethod.Get, $"/resources/Product/{a.Product}", a.Tenant);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, unavailable.StatusCode);
        memberships.Revoked = true;
        using var noLink = await Send(HttpMethod.Get, "/scopes", a.Tenant);
        Assert.Equal(HttpStatusCode.Forbidden, noLink.StatusCode);
    }
}

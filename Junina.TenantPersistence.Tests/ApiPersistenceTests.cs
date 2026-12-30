using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using curitibano.microservico.junina.Security;
using curitibano.microservico.junina.Security.Tenancy;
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

public sealed class ApiPersistenceTests
{
    private sealed class Memberships(Seed a, Seed b) : ITenantMembershipStore
    {
        public volatile bool Revoked;
        public volatile bool Failed;
        public ValueTask<IReadOnlyList<TenantLink>> ListAsync(AuthenticatedIdentity identity, CancellationToken ct)
        {
            if (Failed) throw new IOException("Lab source unavailable.");
            var seed = identity.Subject == "a" ? a : identity.Subject == "b" ? b : null;
            IReadOnlyList<TenantLink> result = seed is null || identity.Issuer != "https://issuer.test" ? [] :
                [new(new(new(seed.Tenant), "synthetic", TenantStatus.Active),
                    new(Guid.NewGuid(), new(seed.Tenant), identity, Revoked ? MembershipStatus.Revoked : MembershipStatus.Active, 1))];
            return ValueTask.FromResult(result);
        }
    }
    private sealed class Factory(string connection, Memberships memberships) : WebApplicationFactory<ApiProgram>
    {
        private readonly RSA key = RSA.Create(2048);
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Homologation");
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?> {
                ["TenantLab:Enabled"] = "true", ["TenantLab:Path"] = Path.Combine(Path.GetTempPath(), "unused-lab.json"),
                ["TenantPersistence:Enabled"] = "true", ["TenantPersistence:ConnectionString"] = connection,
                ["ConnectionStrings:Junina"] = "Data Source=:memory:;Foreign Keys=True"
            }));
            builder.ConfigureServices((context, services) => {
                // Minimal hosting may register services before the test configuration is applied.
                services.AddTenantLab(context.Configuration, context.HostingEnvironment);
                services.AddTenantPersistenceLab(context.Configuration, context.HostingEnvironment);
                services.RemoveAll<ITenantMembershipStore>();
                services.AddSingleton<ITenantMembershipStore>(memberships);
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
                        IssuerSigningKey = new RsaSecurityKey(key), RequireSignedTokens = true,
                        ValidTypes = ["at+jwt"], ClockSkew = TimeSpan.Zero
                    };
                });
            });
        }
        public string Token(string subject)
        {
            var now = DateTime.UtcNow;
            var jwt = new JwtSecurityToken("https://issuer.test", "junina-api",
                [new Claim("sub", subject), new Claim("azp", "lab-human")], now.AddMinutes(-1), now.AddMinutes(5),
                new SigningCredentials(new RsaSecurityKey(key), SecurityAlgorithms.RsaSha256));
            jwt.Header["typ"] = "at+jwt";
            return new JwtSecurityTokenHandler().WriteToken(jwt);
        }
        protected override void Dispose(bool disposing) { base.Dispose(disposing); if (disposing) key.Dispose(); }
    }

    [SqlFact] public async Task HumanMembershipControlsRealSqlPersistence()
    {
        await using var lab = await LabDatabase.Create(true);
        var a = await Fixtures.SeedTenant(lab); var b = await Fixtures.SeedTenant(lab);
        var memberships = new Memberships(a, b);
        using var factory = new Factory(lab.Connection, memberships);
        using var client = factory.CreateClient();
        async Task<HttpResponseMessage> Request(string? user, Guid? tenant)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, "/api/lab/tenant-persistence/products");
            if (user is not null) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", factory.Token(user));
            if (tenant is { } id) req.Headers.Add("X-Tenant-Id", id.ToString("D"));
            return await client.SendAsync(req);
        }
        using var anonymous = await Request(null, a.Tenant); Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        using var absent = await Request("a", null); Assert.Equal(HttpStatusCode.BadRequest, absent.StatusCode);
        using var cross = await Request("a", b.Tenant); Assert.Equal(HttpStatusCode.Forbidden, cross.StatusCode);
        using var okA = await Request("a", a.Tenant); using var okB = await Request("b", b.Tenant);
        Assert.Equal(HttpStatusCode.OK, okA.StatusCode); Assert.Equal(HttpStatusCode.OK, okB.StatusCode);
        var rowsA = await okA.Content.ReadFromJsonAsync<ProductResponse[]>();
        var rowsB = await okB.Content.ReadFromJsonAsync<ProductResponse[]>();
        Assert.Contains(rowsA!, x => x.Id == a.Product); Assert.DoesNotContain(rowsA!, x => x.Id == b.Product);
        Assert.Contains(rowsB!, x => x.Id == b.Product); Assert.DoesNotContain(rowsB!, x => x.Id == a.Product);
        memberships.Revoked = true;
        using var revoked = await Request("a", a.Tenant); Assert.Equal(HttpStatusCode.Forbidden, revoked.StatusCode);
        memberships.Failed = true;
        using var failed = await Request("a", a.Tenant); Assert.Equal(HttpStatusCode.ServiceUnavailable, failed.StatusCode);
    }
    private sealed record ProductResponse(Guid Id, Guid CompanyId, string Sku);
}

using curitibano.microservico.junina.Security;
using curitibano.microservico.junina.Security.Tenancy;
using Junina.SecurityAudit;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using curitibano.microservico.junina.Infra;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace curitibano.microservico.junina.Tests;

public sealed class ApiAuthenticationTests
{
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
    public async Task AllControllerRoutesRequireAuthentication(string method, string path)
    {
        using var factory = new AuthFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        using var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains(response.Headers.WwwAuthenticate, h => h.Scheme == "Bearer");
    }

    [Theory]
    [InlineData("signature")]
    [InlineData("issuer")]
    [InlineData("audience")]
    [InlineData("expired")]
    [InlineData("malformed")]
    [InlineData("id-token")]
    public async Task InvalidTokensAreRejected(string failure)
    {
        using var factory = new AuthFactory();
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.Token(failure));
        using var response = await client.GetAsync("/api/item");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ValidSignedTokenCanAccessApi()
    {
        using var factory = new AuthFactory();
        using var client = factory.CreateClient();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<JuninaDbContext>();
            await db.Database.EnsureCreatedAsync();
        }
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.Token());
        using var response = await client.GetAsync("/api/item");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    public sealed class AuthFactory(IPermissionResolver? resolver = null, IEdgeRegistry? edgeRegistry = null, ISecurityAuditStore? auditStore = null,
        ITenantMembershipStore? tenantStore = null) : WebApplicationFactory<Program>
    {
        private const string Issuer = "https://issuer.test";
        private const string Audience = "junina-api";
        private int _cleaned;
        private readonly RSA _rsa = RSA.Create(2048);
        private readonly string _directory = Directory.CreateTempSubdirectory("junina-auth-test-").FullName;

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(tenantStore is null ? "Testing" : "Homologation");
            if (tenantStore is not null)
                builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["TenantLab:Enabled"] = "true",
                    ["TenantLab:Path"] = Path.Combine(Path.GetTempPath(), "unused-tenant-fixture.json")
                }));
            builder.ConfigureTestServices(services =>
            {
                if (tenantStore is not null)
                {
                    services.RemoveAll<ITenantMembershipStore>();
                    services.AddSingleton(tenantStore);
                }
                services.Configure<HumanClientOptions>(o => o.ClientIds = ["test-human"]);
                services.RemoveAll<IEdgeRegistry>();
                services.AddSingleton<IEdgeRegistry>(edgeRegistry ?? new EmptyEdgeRegistry());
                void ConfigureTestJwt(JwtBearerOptions options, bool edge)
                {
                    options.Authority = string.Empty;
                    options.MetadataAddress = string.Empty;
                    options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(
                        new OpenIdConnectConfiguration { Issuer = Issuer });
                    options.Events.OnMessageReceived = _ => Task.CompletedTask;
                    options.Events.OnTokenValidated = edge ? ApiSecurity.ValidateEdgeClient : ApiSecurity.ValidateHumanClient;
                    options.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidateIssuer = true,
                        ValidIssuer = Issuer,
                        ValidateAudience = true,
                        ValidAudience = edge ? "junina-edge" : Audience,
                        ValidateLifetime = true,
                        RequireExpirationTime = true,
                        ValidateIssuerSigningKey = true,
                        IssuerSigningKey = new RsaSecurityKey(_rsa),
                        RequireSignedTokens = true,
                        ValidTypes = new[] { "at+jwt", "application/at+jwt" },
                        ClockSkew = TimeSpan.Zero
                    };
                }
                services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, o => ConfigureTestJwt(o, false));
                services.PostConfigure<JwtBearerOptions>(EdgePermissions.Scheme, o => ConfigureTestJwt(o, true));

                if (auditStore is not null)
                {
                    services.RemoveAll<ISecurityAuditStore>();
                    services.AddSingleton(auditStore);
                }
                services.RemoveAll<IPermissionResolver>();
                services.AddSingleton(resolver ?? new DefaultTestPermissions());
                services.RemoveAll<DbContextOptions<JuninaDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<JuninaDbContext>>();
                var cs = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder
                {
                    DataSource = Path.Combine(_directory, "test.db"),
                    ForeignKeys = true,
                    Pooling = false
                }.ToString();
                services.AddDbContext<JuninaDbContext>(options => options.UseSqlite(cs));
            });
        }

        public string Token(string? failure = null, string subject = "test-user", string? email = null, string? issuer = null, string client = "test-human", string audience = Audience)
        {
            if (failure == "malformed") return "invalid-token";
            using var otherKey = RSA.Create(2048);
            var key = new RsaSecurityKey(failure == "signature" ? otherKey : _rsa);
            var now = DateTime.UtcNow;
            var token = new JwtSecurityToken(
                issuer: failure == "issuer" ? "https://other.test" : issuer ?? Issuer,
                audience: failure == "audience" ? "other-api" : audience,
                claims: new[] { new Claim("sub", subject), new Claim("azp", client), new Claim("email", email ?? "test@example.test"), new Claim("role", "Administrador") },
                notBefore: now.AddMinutes(-10),
                expires: failure == "expired" ? now.AddMinutes(-2) : now.AddMinutes(5),
                signingCredentials: new SigningCredentials(key, SecurityAlgorithms.RsaSha256));
            token.Header["typ"] = failure == "id-token" ? "JWT" : "at+jwt";
            return new JwtSecurityTokenHandler().WriteToken(token);
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing && Interlocked.Exchange(ref _cleaned, 1) == 0)
            {
                _rsa.Dispose();
                if (Directory.Exists(_directory))
                    Directory.Delete(_directory, recursive: true);
            }
        }
    }
}

internal sealed class DefaultTestPermissions : IPermissionResolver
{
    public ValueTask<IReadOnlySet<string>> ResolveAsync(AuthenticatedIdentity identity, CancellationToken cancellationToken = default)
        => ValueTask.FromResult<IReadOnlySet<string>>(identity == new AuthenticatedIdentity("https://issuer.test", "test-user")
            ? PermissionCatalog.Profile("Administrador")!.ToHashSet(StringComparer.Ordinal)
            : new HashSet<string>(StringComparer.Ordinal));
}

internal sealed class EmptyEdgeRegistry : IEdgeRegistry
{
    public ValueTask<EdgeRegistration?> ResolveAsync(EdgeIdentity identity, CancellationToken cancellationToken = default)
        => ValueTask.FromResult<EdgeRegistration?>(null);
}



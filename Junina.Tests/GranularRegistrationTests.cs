using curitibano.microservico.junina.Security.Granular;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.EntityFrameworkCore;
using Junina.TenantPersistence;
using Xunit;

namespace Junina.Tests;

public sealed class GranularRegistrationTests
{
    private sealed class Host(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "test";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
    private static IConfiguration Config(bool enabled, bool tenant) => new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> {
            ["AuthorizationLab:Enabled"] = enabled.ToString(), ["TenantLab:Enabled"] = tenant.ToString()
        }).Build();
    [Theory] [InlineData("Production", true)] [InlineData("Development", true)] [InlineData("Homologation", false)]
    public void EnabledOutsideApprovedBoundaryFailsClosed(string environment, bool tenant)
    {
        Assert.Throws<InvalidOperationException>(() =>
            new ServiceCollection().AddGranularLab(Config(true, tenant), new Host(environment)));
    }
    [Fact] public void DisabledRegistersNoGranularServices()
    {
        var services = new ServiceCollection().AddGranularLab(Config(false, false), new Host("Production"));
        Assert.Empty(services);
    }
    private sealed record Scope(Guid TenantId) : ITenantOperationScope;
    [Fact] public async Task SeederRemovesOnlyItsOwnDatabaseOnStopAndCanRestart()
    {
        var path = Path.Combine(Path.GetTempPath(), "junina-auth-lab-" + Guid.NewGuid().ToString("N") + ".sqlite");
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
            ["AuthorizationLab:Enabled"] = "true", ["AuthorizationLab:SeedDatabase"] = "true",
            ["AuthorizationLab:SourcePath"] = Path.Combine(Path.GetTempPath(), "unused-auth.json"),
            ["AuthorizationLab:DatabasePath"] = path, ["TenantLab:Enabled"] = "true"
        }).Build();
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(config);
        services.AddGranularLab(config, new Host("Homologation"));
        using var provider = services.BuildServiceProvider();
        var seed = provider.GetServices<IHostedService>().Single();
        Assert.False(File.Exists(path));
        await seed.StartAsync(default);
        try { Assert.True(File.Exists(path)); }
        finally { await seed.StopAsync(default); }
        Assert.False(File.Exists(path));
        using (new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { }
        try
        {
            await Assert.ThrowsAsync<IOException>(() => seed.StartAsync(default));
            await seed.StopAsync(default);
            Assert.True(File.Exists(path));
        }
        finally { File.Delete(path); }
        await seed.StartAsync(default);
        try { Assert.True(File.Exists(path)); }
        finally { await seed.StopAsync(default); }
        Assert.False(File.Exists(path));
    }
    [Fact] public async Task SeederCreatesOnlyAnExclusiveTemporaryDatabase()
    {
        var path = Path.Combine(Path.GetTempPath(), "junina-auth-lab-" + Guid.NewGuid().ToString("N") + ".sqlite");
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
            ["AuthorizationLab:Enabled"] = "true", ["AuthorizationLab:SeedDatabase"] = "true",
            ["AuthorizationLab:SourcePath"] = Path.Combine(Path.GetTempPath(), "unused-auth.json"),
            ["AuthorizationLab:DatabasePath"] = path, ["TenantLab:Enabled"] = "true"
        }).Build();
        Assert.False(File.Exists(path));
        var created = false;
        try {
            var services = new ServiceCollection();
            services.AddSingleton<IConfiguration>(config);
            services.AddGranularLab(config, new Host("Homologation"));
            using var provider = services.BuildServiceProvider();
            var seed = provider.GetServices<IHostedService>().Single();
            await seed.StartAsync(default);
            created = true;
            var cs = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder {
                DataSource = path, Mode = Microsoft.Data.Sqlite.SqliteOpenMode.ReadWrite,
                ForeignKeys = true, Pooling = false }.ToString();
            var options = new DbContextOptionsBuilder<TenantLabDbContext>().UseSqlite(cs).Options;
            using var db = new TenantLabDbContext(options, new Scope(AuthorizationLabIds.TenantA));
            var scopes = await db.ListScopesAsync(default);
            Assert.Equal(7, scopes.Count);
            Assert.All(scopes, x => Assert.Equal(AuthorizationLabIds.TenantA, x.TenantId));
        } finally { if (created) File.Delete(path); }
    }
}

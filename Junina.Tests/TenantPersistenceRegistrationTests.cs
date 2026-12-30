using curitibano.microservico.junina.Security.Tenancy;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace curitibano.microservico.junina.Tests;

public sealed class TenantPersistenceRegistrationTests
{
    [Theory]
    [InlineData("Production")]
    [InlineData("Development")]
    [InlineData("Testing")]
    public void EnabledLabOutsideHomologationFailsClosed(string environment)
    {
        var host = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = environment });
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
            ["TenantLab:Enabled"] = "true", ["TenantPersistence:Enabled"] = "true"
        }).Build();
        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddTenantPersistenceLab(config, host.Environment));
    }

    [Theory]
    [InlineData("Server=localhost;Database=Operational;User ID=lab;Pooling=False;ConnectRetryCount=0")]
    [InlineData("Server=remote;Database=JuninaTenantLab_test;User ID=lab;Pooling=False;ConnectRetryCount=0")]
    [InlineData("Server=localhost;Database=JuninaTenantLab_test;User ID=sa;Pooling=False;ConnectRetryCount=0")]
    [InlineData("Server=localhost;Database=JuninaTenantLab_test;User ID=lab;Pooling=True;ConnectRetryCount=0")]
    [InlineData("Server=localhost;Database=JuninaTenantLab_test;User ID=lab;Pooling=False;ConnectRetryCount=1")]
    [InlineData("Server=localhost;Database=JuninaTenantLab_test;User ID=lab;Pooling=False;ConnectRetryCount=0;MultipleActiveResultSets=True")]
    public void UnsafeConnectionsAreRejectedBeforeOpening(string connection)
    {
        var host = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = "Homologation" });
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
            ["TenantLab:Enabled"] = "true", ["TenantPersistence:Enabled"] = "true",
            ["TenantPersistence:ConnectionString"] = connection
        }).Build();
        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddTenantPersistenceLab(config, host.Environment));
    }

    [Fact] public void DisabledLabDoesNotRegisterPersistence()
    {
        var host = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = "Production" });
        var services = new ServiceCollection();
        services.AddTenantPersistenceLab(new ConfigurationBuilder().Build(), host.Environment);
        Assert.DoesNotContain(services, s => s.ServiceType == typeof(Junina.TenantPersistence.ITenantOperationScope));
    }
}

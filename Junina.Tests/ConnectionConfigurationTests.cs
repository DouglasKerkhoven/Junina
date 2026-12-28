using Microsoft.Extensions.Configuration;
using Xunit;

namespace curitibano.microservico.junina.Tests;

public sealed class ConnectionConfigurationTests
{
    [Fact]
    public void HomologationConnectionIsExplicitAndLegacyDefaultRemainsAvailable()
    {
        var configured = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Junina"] = "Data Source=/data/junina-homolog.db;Foreign Keys=True"
        }).Build();
        var empty = new ConfigurationBuilder().Build();
        Assert.Equal("Data Source=/data/junina-homolog.db;Foreign Keys=True", Program.ConnectionString(configured));
        Assert.Equal("Data Source=itens.db", Program.ConnectionString(empty));
    }
}

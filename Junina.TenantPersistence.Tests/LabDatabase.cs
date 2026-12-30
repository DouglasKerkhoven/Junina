using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Junina.TenantPersistence;

namespace Junina.TenantPersistence.Tests;

internal sealed record Scope(Guid TenantId) : ITenantOperationScope;
internal sealed class LabDatabase : IAsyncDisposable
{
    private readonly string? directory;
    private readonly string? master;
    private readonly string? database;
    private readonly string? login;
    public string Connection { get; }
    public bool Sql { get; }
    private LabDatabase(bool sql, string connection, string? directory = null, string? master = null,
        string? database = null, string? login = null)
        => (Sql, Connection, this.directory, this.master, this.database, this.login) =
            (sql, connection, directory, master, database, login);

    internal static async Task Execute(string cs, string sql)
    {
        await using var connection = new SqlConnection(cs);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql; command.CommandTimeout = 90;
        await command.ExecuteNonQueryAsync();
    }
    private static async Task ExecuteScript(string cs, string script)
    {
        await using var connection = new SqlConnection(cs);
        await connection.OpenAsync();
        foreach (var batch in System.Text.RegularExpressions.Regex.Split(script, @"^[ \t]*GO[ \t]*\r?$",
                     System.Text.RegularExpressions.RegexOptions.Multiline | System.Text.RegularExpressions.RegexOptions.IgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(batch)) continue;
            await using var command = connection.CreateCommand();
            command.CommandText = batch; command.CommandTimeout = 90;
            await command.ExecuteNonQueryAsync();
        }
    }
    public TenantLabDbContext Context(Guid tenant) => new(
        Sql ? new DbContextOptionsBuilder<TenantLabDbContext>().UseSqlServer(Connection).Options
            : new DbContextOptionsBuilder<TenantLabDbContext>().UseSqlite(Connection).Options, new Scope(tenant));

    public static async Task<LabDatabase> Create(bool sql)
    {
        if (!sql)
        {
            var dir = Directory.CreateTempSubdirectory("junina-tenant-lab-").FullName;
            var cs = new SqliteConnectionStringBuilder { DataSource = Path.Combine(dir, "lab.db"), ForeignKeys = true, Pooling = false }.ToString();
            var lab = new LabDatabase(false, cs, dir);
            try
            {
                using var db = lab.Context(Guid.NewGuid());
                await using var connection = new SqliteConnection(cs);
                await connection.OpenAsync();
                await using var command = connection.CreateCommand();
                command.CommandText = db.Database.GenerateCreateScript();
                await command.ExecuteNonQueryAsync();
                return lab;
            }
            catch { await lab.DisposeAsync(); throw; }
        }
        var raw = Environment.GetEnvironmentVariable("SQL_LAB_ADMIN")
            ?? throw new InvalidOperationException("SQL_LAB_ADMIN is required for SQL tests.");
        var builder = new SqlConnectionStringBuilder(raw);
        var host = builder.DataSource.Split(',')[0];
        if (host is not ("127.0.0.1" or "localhost") || !builder.InitialCatalog.Equals("master", StringComparison.OrdinalIgnoreCase)
            || builder.IntegratedSecurity || !builder.UserID.Equals("sa", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Only a disposable loopback SQL lab administrator is supported.");
        builder.Pooling = false; builder.MultipleActiveResultSets = false; builder.ConnectRetryCount = 0;
        var admin = builder.ToString();
        var suffix = Guid.NewGuid().ToString("N");
        var name = "JuninaTenantLab_" + suffix;
        var user = "lab_" + suffix;
        var password = "Aa1!" + Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(24));
        builder.InitialCatalog = name;
        var dbAdmin = builder.ToString();
        var app = new SqlConnectionStringBuilder(dbAdmin) { UserID = user, Password = password }.ToString();
        var result = new LabDatabase(true, app, master: admin, database: name, login: user);
        try
        {
            await Execute(admin, $"CREATE DATABASE [{name}];");
            await Execute(admin, $"CREATE LOGIN [{user}] WITH PASSWORD=N'{password}', CHECK_POLICY=OFF;");
            using var db = result.Context(Guid.NewGuid());
            await ExecuteScript(dbAdmin, db.Database.GenerateCreateScript());
            await Execute(dbAdmin, LabRlsSql.CreateSchema);
            await Execute(dbAdmin, LabRlsSql.CreateFunction);
            await Execute(dbAdmin, LabRlsSql.CreatePolicy);
            await Execute(dbAdmin, $"CREATE USER [{user}] FOR LOGIN [{user}]; GRANT SELECT, INSERT, UPDATE, DELETE ON SCHEMA::lab TO [{user}];");
            return result;
        }
        catch { await result.DisposeAsync(); throw; }
    }
    internal string AdminDatabase
    {
        get { var b = new SqlConnectionStringBuilder(master!) { InitialCatalog = database }; return b.ToString(); }
    }
    internal string Master => master!;
    internal string Name => database!;
    public async ValueTask DisposeAsync()
    {
        if (Sql && master is not null && database is not null && login is not null)
        {
            // Names are generated locally; only this fixture's database and login are removed.
            await Execute(master, $"IF DB_ID(N'{database}') IS NOT NULL BEGIN ALTER DATABASE [{database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{database}]; END;");
            await Execute(master, $"IF SUSER_ID(N'{login}') IS NOT NULL DROP LOGIN [{login}];");
        }
        if (directory is not null) Directory.Delete(directory, recursive: true);
    }
}

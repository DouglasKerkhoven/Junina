using System.Diagnostics;
using Microsoft.Data.Sqlite;
using Xunit;

namespace curitibano.microservico.junina.Tests;

public sealed class DatabaseToolsTests
{
    [Fact]
    public async Task InspectVerifyBackupAndRestoreTestUseOnlyTemporaryDatabase()
    {
        var root = Path.Combine(Path.GetTempPath(), "junina-tools-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var source = Path.Combine(root, "source.db");
            var backup = Path.Combine(root, "backup.db");
            await CreateDatabase(source);
            var originalHash = await Hash(source);
            var inspected = await Run("inspect", source); Assert.True(inspected.Code == 0, inspected.Output);
            var verified = await Run("verify", source); Assert.True(verified.Code == 0, verified.Output);
            var backedUp = await Run("backup", source, backup); Assert.True(backedUp.Code == 0, backedUp.Output);
            Assert.Equal(originalHash, await Hash(source));
            var verifiedBackup = await Run("verify", backup); Assert.True(verifiedBackup.Code == 0, verifiedBackup.Output);
            var restored = await Run("restore-test", backup); Assert.True(restored.Code == 0, restored.Output);
            Assert.Equal(originalHash, await Hash(source));
            Assert.NotEqual(0, (await Run("backup", source, backup)).Code);
            Assert.NotEqual(0, (await Run("backup", source, source)).Code);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public async Task VerifyRejectsMissingExpectedTables()
    {
        var root = Path.Combine(Path.GetTempPath(), "junina-tools-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var db = Path.Combine(root, "partial.db");
            await using (var connection = new SqliteConnection("Data Source=" + db))
            {
                await connection.OpenAsync();
                await using var command = connection.CreateCommand();
                command.CommandText = "CREATE TABLE Itens(Id INTEGER PRIMARY KEY);";
                await command.ExecuteNonQueryAsync();
            }
            Assert.NotEqual(0, (await Run("verify", db)).Code);
        }
        finally { Directory.Delete(root, true); }
    }

    private static async Task CreateDatabase(string path)
    {
        await using var connection = new SqliteConnection("Data Source=" + path);
        await connection.OpenAsync();
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            PRAGMA foreign_keys=ON;
            CREATE TABLE Itens(Id INTEGER PRIMARY KEY, Descricao TEXT NOT NULL);
            CREATE TABLE Venda(Id INTEGER PRIMARY KEY, ItemId INTEGER NOT NULL REFERENCES Itens(Id) ON DELETE NO ACTION);
            CREATE TABLE IdempotencyRecords(Id INTEGER PRIMARY KEY, IdempotencyKey TEXT NOT NULL UNIQUE);
            CREATE TABLE __EFMigrationsHistory(MigrationId TEXT PRIMARY KEY, ProductVersion TEXT NOT NULL);
            INSERT INTO Itens VALUES(1,'fixture');
            INSERT INTO Venda VALUES(1,1);
            INSERT INTO IdempotencyRecords VALUES(1,'fixture-key');
            INSERT INTO __EFMigrationsHistory VALUES('test-migration','10.0.16');
            """;
        await cmd.ExecuteNonQueryAsync();
    }

    private static string ToolDll
    {
        get
        {
            var dll = Path.Combine(AppContext.BaseDirectory, "DatabaseTools", "Junina.DatabaseTools.dll");
            if (!File.Exists(dll)) throw new FileNotFoundException("DatabaseTools CLI was not copied into test output.", dll);
            return dll;
        }
    }

    private static async Task<(int Code, string Output)> Run(params string[] args)
    {
        var psi = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        psi.ArgumentList.Add(ToolDll);
        foreach (var arg in args) psi.ArgumentList.Add(arg);
        using var process = Process.Start(psi)!;
        var output = await process.StandardOutput.ReadToEndAsync();
        var error = await process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        return (process.ExitCode, output + error);
    }

    private static async Task<string> Hash(string path)
    {
        await using var stream = File.OpenRead(path);
        return Convert.ToHexString(await System.Security.Cryptography.SHA256.HashDataAsync(stream));
    }
}
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Xunit;

namespace curitibano.microservico.junina.Tests;

public sealed class DatabaseToolsTests
{
    [Fact]
    public async Task MissingSourceIsRejectedByEveryCommandWithoutCreatingDestination()
    {
        using var sandbox = new TestSandbox();
        var missing = Path.Combine(sandbox.Path, "missing.db");
        var destination = Path.Combine(sandbox.Path, "never-created.db");
        foreach (var command in new[] { new[] { "inspect", missing }, new[] { "verify", missing }, new[] { "backup", missing, destination }, new[] { "restore-test", missing } })
        {
            var result = await Run(command);
            Assert.NotEqual(0, result.Code);
            Assert.Contains("SQLite file not found", result.Output);
            Assert.False(File.Exists(destination));
        }
    }

    [Fact]
    public async Task CorruptDatabaseIsRejectedWithoutReportingSuccessOrLeavingBackup()
    {
        using var sandbox = new TestSandbox();
        var corrupt = Path.Combine(sandbox.Path, "corrupt.db");
        var destination = Path.Combine(sandbox.Path, "backup.db");
        await File.WriteAllBytesAsync(corrupt, Enumerable.Range(0, 1024).Select(i => (byte)(i * 31)).ToArray());
        foreach (var command in new[] { new[] { "inspect", corrupt }, new[] { "verify", corrupt }, new[] { "backup", corrupt, destination }, new[] { "restore-test", corrupt } })
        {
            var result = await Run(command);
            Assert.NotEqual(0, result.Code);
            Assert.NotEmpty(result.Output);
            Assert.DoesNotContain("[", result.Output);
        }
        Assert.False(File.Exists(destination));
    }

    [Fact]
    public async Task InvalidForeignKeyIsDetectedByAllCommandsAndNeverBackedUpAsValid()
    {
        using var sandbox = new TestSandbox();
        var source = Path.Combine(sandbox.Path, "fk-invalid.db");
        var backup = Path.Combine(sandbox.Path, "backup.db");
        await CreateDatabase(source);
        await using (var db = new SqliteConnection("Data Source=" + source + ";Pooling=False"))
        {
            await db.OpenAsync();
            await using var cmd = db.CreateCommand();
            cmd.CommandText = "PRAGMA foreign_keys=OFF; INSERT INTO Venda(Id,ItemId) VALUES(9,999);";
            await cmd.ExecuteNonQueryAsync();
        }

        var inspect = await Run("inspect", source);
        Assert.NotEqual(0, inspect.Code);
        Assert.Contains("\"ForeignKeyViolations\": 1", inspect.Output);
        Assert.NotEqual(0, (await Run("verify", source)).Code);
        var backupResult = await Run("backup", source, backup);
        Assert.NotEqual(0, backupResult.Code);
        Assert.Contains("failed validation", backupResult.Output);
        Assert.False(File.Exists(backup));
        Assert.NotEqual(0, (await Run("restore-test", source)).Code);
    }

    [Fact]
    public async Task WalBackupIncludesCommittedChangesAndLeavesSourceFilesUnchanged()
    {
        using var sandbox = new TestSandbox();
        var source = Path.Combine(sandbox.Path, "wal-source.db");
        var backup = Path.Combine(sandbox.Path, "wal-backup.db");
        await CreateDatabase(source);
        await using var writer = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = source, Pooling = false }.ToString());
        await writer.OpenAsync();
        await using (var setup = writer.CreateCommand())
        {
            setup.CommandText = "PRAGMA journal_mode=WAL; PRAGMA wal_autocheckpoint=0; INSERT INTO Itens(Id,Descricao) VALUES(2,'committed-in-wal');";
            await setup.ExecuteNonQueryAsync();
        }
        var wal = source + "-wal";
        Assert.True(File.Exists(wal) && new FileInfo(wal).Length > 0, "Committed WAL fixture was not retained.");
        var before = Snapshot(source);
        var backupResult = await Run("backup", source, backup);
        Assert.Equal(0, backupResult.Code);
        Assert.Equal(before, Snapshot(source));
        Assert.Equal(0, (await Run("verify", backup)).Code);
        Assert.Equal(2, await CountItems(backup));
        Assert.Contains("committed-in-wal", await ReadItemDescriptions(backup));
        var restore = await Run("restore-test", backup);
        Assert.Equal(0, restore.Code);
        Assert.Contains("\"passed\": true", restore.Output);
    }

    [Fact]
    public async Task ConcurrentBackupsReserveDestinationAtomicallyAndKeepOneValidResult()
    {
        using var sandbox = new TestSandbox();
        var source = Path.Combine(sandbox.Path, "source.db");
        var destination = Path.Combine(sandbox.Path, "shared-backup.db");
        await CreateDatabase(source);
        var results = await Task.WhenAll(Run("backup", source, destination), Run("backup", source, destination));
        Assert.Single(results.Where(r => r.Code == 0));
        Assert.Single(results.Where(r => r.Code != 0));
        Assert.True(File.Exists(destination));
        Assert.Equal(0, (await Run("verify", destination)).Code);
        Assert.Equal(1, await CountItems(destination));
    }

    [Fact]
    public async Task BackupValidatesHashRejectsUnsafeTargetsAndPreservesOrigin()
    {
        using var sandbox = new TestSandbox();
        var source = Path.Combine(sandbox.Path, "source.db");
        var backup = Path.Combine(sandbox.Path, "backup.db");
        await CreateDatabase(source);
        var before = Snapshot(source);
        var result = await Run("backup", source, backup);
        Assert.Equal(0, result.Code);
        Assert.Equal(before, Snapshot(source));
        Assert.NotEqual(0, (await Run("backup", source, backup)).Code);
        Assert.NotEqual(0, (await Run("backup", source, source)).Code);
        Assert.NotEqual(0, (await Run("backup", source, Path.Combine(AppContext.BaseDirectory, Guid.NewGuid() + ".db"))).Code);

        using var json = JsonDocument.Parse(result.Output);
        var reportedHash = json.RootElement.GetProperty("sha256").GetString();
        Assert.Equal(await Hash(backup), reportedHash);
        Assert.Equal("ok", json.RootElement.GetProperty("report").GetProperty("Integrity").GetString());
        Assert.Equal(0, json.RootElement.GetProperty("report").GetProperty("ForeignKeyViolations").GetInt32());
    }

    [Fact]
    public async Task RestoreTestComparesSchemaAndLogicalRowsAndCleansOnlyItsOwnDirectory()
    {
        using var sandbox = new TestSandbox();
        var source = Path.Combine(sandbox.Path, "source.db");
        await CreateDatabase(source);
        var before = Snapshot(source);
        var sentinel = Path.Combine(sandbox.Path, "keep.txt");
        await File.WriteAllTextAsync(sentinel, "pre-existing sentinel");
        var restored = await Run("restore-test", source);
        Assert.Equal(0, restored.Code);
        Assert.Contains("\"passed\": true", restored.Output);
        Assert.Contains("\"SchemaHash\"", restored.Output);
        Assert.Contains("\"TableHashes\"", restored.Output);
        using var resultJson = JsonDocument.Parse(restored.Output);
        var restoredPath = resultJson.RootElement.GetProperty("restored").GetString()!;
        Assert.False(File.Exists(restoredPath));
        Assert.False(Directory.Exists(Path.GetDirectoryName(restoredPath)));
        Assert.Equal(before, Snapshot(source));
        Assert.Equal("pre-existing sentinel", await File.ReadAllTextAsync(sentinel));
        Assert.Equal(1, await CountItems(source));
    }

    [Fact]
    public async Task InspectAndVerifyAreReadOnlyAndRejectMissingExpectedTables()
    {
        using var sandbox = new TestSandbox();
        var full = Path.Combine(sandbox.Path, "full.db");
        await CreateDatabase(full);
        var before = Snapshot(full);
        Assert.Equal(0, (await Run("inspect", full)).Code);
        Assert.Equal(0, (await Run("verify", full)).Code);
        Assert.Equal(before, Snapshot(full));

        var partial = Path.Combine(sandbox.Path, "partial.db");
        await using (var connection = new SqliteConnection("Data Source=" + partial + ";Pooling=False"))
        {
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = "CREATE TABLE Itens(Id INTEGER PRIMARY KEY);";
            await command.ExecuteNonQueryAsync();
        }
        Assert.NotEqual(0, (await Run("verify", partial)).Code);
    }

    private static async Task CreateDatabase(string path)
    {
        await using var connection = new SqliteConnection("Data Source=" + path + ";Pooling=False");
        await connection.OpenAsync();
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            PRAGMA foreign_keys=ON;
            CREATE TABLE Itens(Id INTEGER PRIMARY KEY, Descricao TEXT NOT NULL);
            CREATE TABLE Venda(Id INTEGER PRIMARY KEY, ItemId INTEGER NOT NULL REFERENCES Itens(Id) ON DELETE NO ACTION);
            CREATE TABLE IdempotencyRecords(Id INTEGER PRIMARY KEY, IdempotencyKey TEXT NOT NULL UNIQUE, Payload BLOB NULL);
            CREATE TABLE __EFMigrationsHistory(MigrationId TEXT PRIMARY KEY, ProductVersion TEXT NOT NULL);
            CREATE INDEX IX_Venda_ItemId ON Venda(ItemId);
            INSERT INTO Itens VALUES(1,'fixture');
            INSERT INTO Venda VALUES(1,1);
            INSERT INTO IdempotencyRecords VALUES(1,'fixture-key',X'0102FF');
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
        using var process = Process.Start(psi) ?? throw new InvalidOperationException("Could not start DatabaseTools CLI.");
        var outputTask = process.StandardOutput.ReadToEndAsync();
        var errorTask = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        return (process.ExitCode, await outputTask + await errorTask);
    }

    private static string Snapshot(string path)
    {
        var snapshots = new List<string>();
        foreach (var file in new[] { path, path + "-wal" })
        {
            if (!File.Exists(file))
            {
                snapshots.Add("missing");
                continue;
            }
            var info = new FileInfo(file);
            snapshots.Add($"{info.Length}:{info.LastWriteTimeUtc.Ticks}:{Hash(file).GetAwaiter().GetResult()}");
        }
        return string.Join("|", snapshots);
    }

    private static async Task<string> Hash(string path)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return Convert.ToHexString(await SHA256.HashDataAsync(stream));
    }

    private static async Task<long> CountItems(string path)
    {
        await using var db = new SqliteConnection("Data Source=" + path + ";Mode=ReadOnly;Pooling=False");
        await db.OpenAsync();
        await using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM Itens";
        return (long)(await cmd.ExecuteScalarAsync())!;
    }

    private static async Task<string> ReadItemDescriptions(string path)
    {
        await using var db = new SqliteConnection("Data Source=" + path + ";Mode=ReadOnly;Pooling=False");
        await db.OpenAsync();
        await using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT group_concat(Descricao, ',') FROM Itens";
        return (string)(await cmd.ExecuteScalarAsync())!;
    }

    private sealed class TestSandbox : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "junina-tools-tests-" + Guid.NewGuid().ToString("N"));
        public TestSandbox() => Directory.CreateDirectory(Path);
        public void Dispose() { if (Directory.Exists(Path)) Directory.Delete(Path, recursive: true); }
    }
}

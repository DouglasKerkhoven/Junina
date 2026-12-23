using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;

if (args.Length < 2)
{
    Console.Error.WriteLine("Usage: Junina.DatabaseTools <inspect|verify|backup|restore-test> <absolute-path> [destination]");
    return 2;
}

try
{
    var command = args[0].ToLowerInvariant();
    var source = Absolute(args[1]);
    switch (command)
    {
        case "inspect":
        case "verify":
        {
            if (!File.Exists(source)) throw new FileNotFoundException("SQLite file not found.", source);
            var inspection = await InspectAsync(source);
            Console.WriteLine(JsonSerializer.Serialize(inspection, new JsonSerializerOptions { WriteIndented = true }));
            return command == "verify" && (inspection.Integrity != "ok" || inspection.ForeignKeyViolations != 0 || inspection.MissingTables.Length != 0) ? 1 : 0;
        }
        case "backup":
        {
            if (args.Length != 3) throw new ArgumentException("backup requires an explicit destination path.");
            var destination = Absolute(args[2]);
            if (source.Equals(destination, StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Source and destination must differ.");
            if (File.Exists(destination)) throw new IOException("Destination exists; refusing to overwrite it.");
            if (IsInsideRepository(destination)) throw new IOException("Backups must be stored outside the repository.");
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            await BackupAsync(source, destination);
            var report = await InspectAsync(destination);
            await using var backupStream = File.OpenRead(destination);
            var hash = Convert.ToHexString(await SHA256.HashDataAsync(backupStream));
            if (report.Integrity != "ok" || report.ForeignKeyViolations != 0) throw new InvalidDataException("Backup validation failed.");
            Console.WriteLine(JsonSerializer.Serialize(new { source, destination, sha256 = hash, report }, new JsonSerializerOptions { WriteIndented = true }));
            return 0;
        }
        case "restore-test":
        {
            var temp = Path.Combine(Path.GetTempPath(), $"junina-restore-{Guid.NewGuid():N}");
            Directory.CreateDirectory(temp);
            var restored = Path.Combine(temp, "restored.db");
            try
            {
                await BackupAsync(source, restored);
                var originalReport = await InspectAsync(source);
                var restoredReport = await InspectAsync(restored);
                if (originalReport.Integrity != restoredReport.Integrity ||
                    originalReport.ItemCount != restoredReport.ItemCount ||
                    originalReport.SaleCount != restoredReport.SaleCount ||
                    originalReport.IdempotencyCount != restoredReport.IdempotencyCount ||
                    !originalReport.Migrations.SequenceEqual(restoredReport.Migrations, StringComparer.Ordinal))
                    throw new InvalidDataException("Restored copy does not match source diagnostics.");
                Console.WriteLine(JsonSerializer.Serialize(new { source, restored, passed = true, originalReport, restoredReport }, new JsonSerializerOptions { WriteIndented = true }));
                return 0;
            }
            finally { Directory.Delete(temp, recursive: true); }
        }
        default: throw new ArgumentException("Command must be inspect, verify, backup, or restore-test.");
    }
}
catch (Exception ex)
{
    Console.Error.WriteLine($"{ex.GetType().Name}: {ex.Message}");
    return 1;
}

static string Absolute(string path)
{
    if (!Path.IsPathFullyQualified(path)) throw new ArgumentException("An absolute filesystem path is required.");
    return Path.GetFullPath(path);
}

static bool IsInsideRepository(string path)
{
    for (var current = new DirectoryInfo(Path.GetDirectoryName(path)!); current is not null; current = current.Parent)
        if (Directory.Exists(Path.Combine(current.FullName, ".git"))) return true;
    return false;
}

static string ReadOnlyConnection(string path) => new SqliteConnectionStringBuilder
{
    DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false
}.ToString();

static async Task BackupAsync(string source, string destination)
{
    if (!File.Exists(source)) throw new FileNotFoundException("SQLite file not found.", source);
    await using (var reservation = new FileStream(destination, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
        await reservation.FlushAsync();
    await using var src = new SqliteConnection(ReadOnlyConnection(source));
    await using var dst = new SqliteConnection(new SqliteConnectionStringBuilder
    {
        DataSource = destination, Mode = SqliteOpenMode.ReadWriteCreate, Pooling = false
    }.ToString());
    await src.OpenAsync();
    await dst.OpenAsync();
    src.BackupDatabase(dst);
}

static async Task<Report> InspectAsync(string path)
{
    await using var db = new SqliteConnection(ReadOnlyConnection(path));
    await db.OpenAsync();
    var version = Convert.ToString(await Scalar(db, "SELECT sqlite_version();")) ?? "unknown";
    var integrity = Convert.ToString(await Scalar(db, "PRAGMA integrity_check;")) ?? "unknown";
    var fk = await Rows(db, "PRAGMA foreign_key_check;");
    var tables = await Rows(db, "SELECT name FROM sqlite_master WHERE type='table' ORDER BY name;");
    var names = tables.Select(x => x[0]).ToHashSet(StringComparer.OrdinalIgnoreCase);
    var migrations = names.Contains("__EFMigrationsHistory")
        ? (await Rows(db, "SELECT MigrationId FROM __EFMigrationsHistory ORDER BY MigrationId;")).Select(x => x[0]).ToArray()
        : Array.Empty<string>();
    return new Report(Path.GetFullPath(path), new FileInfo(path).Length, File.GetLastWriteTimeUtc(path), version, integrity, fk.Count,
        names.Contains("Itens") ? await Count(db, "Itens") : null,
        names.Contains("Venda") ? await Count(db, "Venda") : null,
        names.Contains("IdempotencyRecords") ? await Count(db, "IdempotencyRecords") : null,
        migrations, new[] { "Itens", "Venda", "IdempotencyRecords", "__EFMigrationsHistory" }.Where(n => !names.Contains(n)).ToArray());
}

static async Task<object?> Scalar(SqliteConnection db, string sql)
{
    await using var cmd = db.CreateCommand(); cmd.CommandText = sql; return await cmd.ExecuteScalarAsync();
}
static async Task<long> Count(SqliteConnection db, string table)
{
    await using var cmd = db.CreateCommand(); cmd.CommandText = $"SELECT COUNT(*) FROM \"{table}\";"; return (long)(await cmd.ExecuteScalarAsync() ?? 0L);
}
static async Task<List<string[]>> Rows(SqliteConnection db, string sql)
{
    var result = new List<string[]>();
    await using var cmd = db.CreateCommand(); cmd.CommandText = sql;
    await using var reader = await cmd.ExecuteReaderAsync();
    while (await reader.ReadAsync())
    {
        var row = new string[reader.FieldCount];
        for (var i = 0; i < row.Length; i++) row[i] = Convert.ToString(reader.GetValue(i)) ?? "";
        result.Add(row);
    }
    return result;
}
record Report(string Path, long Bytes, DateTime ModifiedUtc, string SQLiteVersion, string Integrity, int ForeignKeyViolations,
    long? ItemCount, long? SaleCount, long? IdempotencyCount, string[] Migrations, string[] MissingTables);
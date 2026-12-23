using System.Globalization;
using System.Security.Cryptography;
using System.Text;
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
            var report = await InspectAsync(source);
            Console.WriteLine(JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
            return IsValid(report) ? 0 : 1;
        }
        case "backup":
        {
            if (args.Length != 3) throw new ArgumentException("backup requires an explicit destination path.");
            var destination = Absolute(args[2]);
            if (SamePath(source, destination)) throw new ArgumentException("Source and destination must differ.");
            if (IsInsideRepository(destination)) throw new IOException("Backups must be stored outside the repository.");
            var sourceReport = await InspectAsync(source);
            EnsureValid(sourceReport, "Source database");
            await BackupAsync(source, destination);
            try
            {
                var backupReport = await InspectAsync(destination);
                EnsureEquivalent(sourceReport, backupReport);
                await using var stream = File.OpenRead(destination);
                var hash = Convert.ToHexString(await SHA256.HashDataAsync(stream));
                Console.WriteLine(JsonSerializer.Serialize(new { source, destination, sha256 = hash, report = backupReport }, new JsonSerializerOptions { WriteIndented = true }));
                return 0;
            }
            catch
            {
                File.Delete(destination);
                throw;
            }
        }
        case "restore-test":
        {
            var sourceReport = await InspectAsync(source);
            EnsureValid(sourceReport, "Source database");
            var temp = Path.Combine(Path.GetTempPath(), $"junina-restore-{Guid.NewGuid():N}");
            Directory.CreateDirectory(temp);
            var restored = Path.Combine(temp, "restored.db");
            try
            {
                await BackupAsync(source, restored);
                var restoredReport = await InspectAsync(restored);
                EnsureEquivalent(sourceReport, restoredReport);
                Console.WriteLine(JsonSerializer.Serialize(new { source, restored, passed = true, sourceReport, restoredReport }, new JsonSerializerOptions { WriteIndented = true }));
                return 0;
            }
            finally
            {
                if (Directory.Exists(temp)) Directory.Delete(temp, recursive: true);
            }
        }
        default: throw new ArgumentException("Command must be inspect, verify, backup, or restore-test.");
    }
}
catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException)
{
    Console.Error.WriteLine($"{ex.GetType().Name}: {ex.Message}");
    return 1;
}

static string Absolute(string path)
{
    if (!Path.IsPathFullyQualified(path)) throw new ArgumentException("An absolute filesystem path is required.");
    return Path.GetFullPath(path);
}

static bool SamePath(string left, string right) =>
    string.Equals(Path.GetFullPath(left).TrimEnd(Path.DirectorySeparatorChar), Path.GetFullPath(right).TrimEnd(Path.DirectorySeparatorChar),
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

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
    var reserved = false;
    try
    {
        await using (var reservation = new FileStream(destination, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
        {
            reserved = true;
            await reservation.FlushAsync();
        }
        await using var src = new SqliteConnection(ReadOnlyConnection(source));
        await using var dst = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = destination, Mode = SqliteOpenMode.ReadWriteCreate, Pooling = false
        }.ToString());
        await src.OpenAsync();
        await dst.OpenAsync();
        src.BackupDatabase(dst);
    }
    catch
    {
        if (reserved) File.Delete(destination);
        throw;
    }
}

static async Task<Report> InspectAsync(string path)
{
    if (!File.Exists(path)) throw new FileNotFoundException("SQLite file not found.", path);
    await using var db = new SqliteConnection(ReadOnlyConnection(path));
    await db.OpenAsync();
    var version = Convert.ToString(await Scalar(db, "SELECT sqlite_version();"), CultureInfo.InvariantCulture) ?? "unknown";
    var integrityRows = await Rows(db, "PRAGMA integrity_check;");
    var integrity = integrityRows.Count == 1 ? integrityRows[0][0] : string.Join("; ", integrityRows.Select(x => x[0]));
    var fk = await Rows(db, "PRAGMA foreign_key_check;");
    var tables = await Rows(db, "SELECT name FROM sqlite_master WHERE type='table' AND name NOT LIKE 'sqlite_%' ORDER BY name;");
    var names = tables.Select(x => x[0]).ToArray();
    var migrations = names.Contains("__EFMigrationsHistory", StringComparer.OrdinalIgnoreCase)
        ? (await Rows(db, "SELECT MigrationId FROM __EFMigrationsHistory ORDER BY MigrationId;")).Select(x => x[0]).ToArray()
        : Array.Empty<string>();
    var missing = new[] { "Itens", "Venda", "IdempotencyRecords", "__EFMigrationsHistory" }.Where(n => !names.Contains(n, StringComparer.OrdinalIgnoreCase)).ToArray();
    var schemaRows = await Rows(db, "SELECT type, name, tbl_name, COALESCE(sql,'') FROM sqlite_master WHERE name NOT LIKE 'sqlite_%' ORDER BY type, name, tbl_name;");
    var schemaHash = HashText(JsonSerializer.Serialize(schemaRows));
    var tableHashes = new SortedDictionary<string, string>(StringComparer.Ordinal);
    foreach (var table in names.OrderBy(x => x, StringComparer.Ordinal))
        tableHashes[table] = await HashTable(db, table);
    return new Report(Path.GetFullPath(path), new FileInfo(path).Length, version, integrity, fk.Count,
        missing, migrations, schemaHash, tableHashes);
}

static bool IsValid(Report report) => string.Equals(report.Integrity, "ok", StringComparison.OrdinalIgnoreCase) &&
    report.ForeignKeyViolations == 0 && report.MissingTables.Length == 0;

static void EnsureValid(Report report, string label)
{
    if (!IsValid(report))
        throw new InvalidDataException($"{label} failed validation (integrity={report.Integrity}, foreignKeyViolations={report.ForeignKeyViolations}, missingTables={report.MissingTables.Length}).");
}

static void EnsureEquivalent(Report source, Report copy)
{
    EnsureValid(copy, "Copied database");
    if (!string.Equals(source.SchemaHash, copy.SchemaHash, StringComparison.Ordinal))
        throw new InvalidDataException("Restored schema differs from source.");
    if (!source.Migrations.SequenceEqual(copy.Migrations, StringComparer.Ordinal))
        throw new InvalidDataException("Restored migration history differs from source.");
    if (!source.TableHashes.Keys.SequenceEqual(copy.TableHashes.Keys, StringComparer.Ordinal))
        throw new InvalidDataException("Restored table set differs from source.");
    foreach (var table in source.TableHashes.Keys)
        if (!string.Equals(source.TableHashes[table], copy.TableHashes[table], StringComparison.Ordinal))
            throw new InvalidDataException($"Restored logical contents differ for table '{table}'.");
}

static async Task<string> HashTable(SqliteConnection db, string table)
{
    var quoted = "\"" + table.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    await using var cmd = db.CreateCommand();
    cmd.CommandText = $"SELECT * FROM {quoted};";
    await using var reader = await cmd.ExecuteReaderAsync();
    var rowHashes = new List<string>();
    while (await reader.ReadAsync())
    {
        var row = new StringBuilder();
        for (var i = 0; i < reader.FieldCount; i++)
        {
            object value = reader.GetValue(i);
            var encoded = value switch
            {
                DBNull => "N:",
                byte[] bytes => "B:" + Convert.ToHexString(bytes),
                string text => "T:" + text,
                long number => "I:" + number.ToString(CultureInfo.InvariantCulture),
                int number => "I:" + number.ToString(CultureInfo.InvariantCulture),
                double number => "R:" + number.ToString("R", CultureInfo.InvariantCulture),
                float number => "R:" + number.ToString("R", CultureInfo.InvariantCulture),
                _ => "V:" + Convert.ToString(value, CultureInfo.InvariantCulture)
            } ?? "V:";
            row.Append(encoded.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(encoded).Append('|');
        }
        rowHashes.Add(HashText(row.ToString()));
    }
    rowHashes.Sort(StringComparer.Ordinal);
    return HashText(JsonSerializer.Serialize(new { columns = Enumerable.Range(0, reader.FieldCount).Select(reader.GetName).ToArray(), rows = rowHashes }));
}

static string HashText(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

static async Task<object?> Scalar(SqliteConnection db, string sql)
{
    await using var cmd = db.CreateCommand(); cmd.CommandText = sql; return await cmd.ExecuteScalarAsync();
}
static async Task<List<string[]>> Rows(SqliteConnection db, string sql)
{
    var result = new List<string[]>();
    await using var cmd = db.CreateCommand(); cmd.CommandText = sql;
    await using var reader = await cmd.ExecuteReaderAsync();
    while (await reader.ReadAsync())
    {
        var row = new string[reader.FieldCount];
        for (var i = 0; i < row.Length; i++) row[i] = Convert.ToString(reader.GetValue(i), CultureInfo.InvariantCulture) ?? "";
        result.Add(row);
    }
    return result;
}
record Report(string Path, long Bytes, string SQLiteVersion, string Integrity, int ForeignKeyViolations,
    string[] MissingTables, string[] Migrations, string SchemaHash, SortedDictionary<string, string> TableHashes);

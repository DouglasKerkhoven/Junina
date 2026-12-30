using Microsoft.Data.Sqlite;

namespace Junina.TenantPersistence;

// The host must derive the scope from a validated device assignment. File access is a host trust boundary.
public static class EdgeTenantFile
{
    public static async Task<SqliteConnection> OpenAsync(string absolutePath, ITenantOperationScope scope, CancellationToken ct = default)
    {
        if (!Path.IsPathFullyQualified(absolutePath) || scope.TenantId == Guid.Empty ||
            new FileInfo(absolutePath).LinkTarget is not null)
            throw new InvalidOperationException("Invalid tenant file or assignment.");
        var cs = new SqliteConnectionStringBuilder {
            DataSource = absolutePath, Mode = SqliteOpenMode.ReadWrite, ForeignKeys = true, Pooling = false
        }.ToString();
        var connection = new SqliteConnection(cs);
        try {
            await connection.OpenAsync(ct);
            await using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA foreign_keys;";
            if (Convert.ToInt32(await command.ExecuteScalarAsync(ct)) != 1)
                throw new InvalidOperationException("Foreign keys are required.");
            command.CommandText = "SELECT TenantId FROM __TenantFileIdentity;";
            await using var reader = await command.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct) || !Guid.TryParse(reader.GetString(0), out var id) ||
                id != scope.TenantId || await reader.ReadAsync(ct))
                throw new InvalidOperationException("Tenant file assignment mismatch.");
            return connection;
        }
        catch { await connection.DisposeAsync(); throw; }
    }
}

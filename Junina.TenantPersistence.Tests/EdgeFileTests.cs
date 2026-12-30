using Junina.TenantPersistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Junina.TenantPersistence.Tests;

public sealed class EdgeFileTests
{
    [Fact] public async Task FileAssignmentForeignKeysAndTransactions()
    {
        var dir = Directory.CreateTempSubdirectory("junina-edge-file-");
        var a = LabIds.New(); var b = LabIds.New();
        try {
            async Task<string> Provision(Guid tenant)
            {
                var path = Path.Combine(dir.FullName, tenant + ".db");
                using (File.Open(path, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { }
                var cs = new SqliteConnectionStringBuilder { DataSource = path, ForeignKeys = true, Pooling = false }.ToString();
                await using var c = new SqliteConnection(cs); await c.OpenAsync();
                using var db = new TenantLabDbContext(new DbContextOptionsBuilder<TenantLabDbContext>().UseSqlite(c).Options, new Scope(tenant));
                await using var cmd = c.CreateCommand();
                cmd.CommandText = db.Database.GenerateCreateScript() +
                    "CREATE TABLE __TenantFileIdentity(TenantId TEXT NOT NULL PRIMARY KEY);";
                await cmd.ExecuteNonQueryAsync();
                cmd.CommandText = "INSERT INTO __TenantFileIdentity VALUES($tenant);";
                cmd.Parameters.AddWithValue("$tenant", tenant.ToString("D")); await cmd.ExecuteNonQueryAsync();
                db.Add(new LabTenant { TenantId = tenant, Name = "edge" });
                await db.SaveChangesAsync();
                return path;
            }
            var fileA = await Provision(a); var fileB = await Provision(b);
            await Assert.ThrowsAsync<InvalidOperationException>(() => EdgeTenantFile.OpenAsync(fileA, new Scope(b)));
            await Assert.ThrowsAsync<InvalidOperationException>(() => EdgeTenantFile.OpenAsync(fileB, new Scope(a)));
            await using var connection = await EdgeTenantFile.OpenAsync(fileA, new Scope(a));
            await using var tx = await connection.BeginTransactionAsync();
            await using var command = connection.CreateCommand();
            command.Transaction = (SqliteTransaction)tx;
            command.CommandText = "INSERT INTO Companies(TenantId,Id,Name) VALUES($tenant,$id,'bad');";
            command.Parameters.AddWithValue("$tenant", b); command.Parameters.AddWithValue("$id", LabIds.New());
            await Assert.ThrowsAsync<SqliteException>(() => command.ExecuteNonQueryAsync());
            await tx.RollbackAsync();
        }
        finally { Directory.Delete(dir.FullName, recursive: true); }
    }
}

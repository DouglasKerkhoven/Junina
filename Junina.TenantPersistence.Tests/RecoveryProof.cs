using System.Security.Cryptography;
using System.Text;
using Junina.TenantPersistence;
using Microsoft.Data.SqlClient;
using Xunit;

namespace Junina.TenantPersistence.Tests;

internal static class RecoveryProof
{
    private static readonly string[] Order = ["Tenants", "Companies", "Establishments", "Products", "Events",
        "Stocks", "Sales", "SaleItems", "Payments", "Idempotency"];

    private static async Task Execute(SqlConnection connection, string text, SqlTransaction? tx = null, Guid? tenant = null)
    {
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = tx; cmd.CommandTimeout = 120; cmd.CommandText = text;
        if (tenant is { } id) cmd.Parameters.AddWithValue("@tenant", id);
        await cmd.ExecuteNonQueryAsync();
    }
    private static async Task<string> Digest(string cs, Guid tenant)
    {
        await using var c = new SqlConnection(cs); await c.OpenAsync();
        await TenantSessionInterceptor.ConfigureAsync(c, tenant, default);
        var text = new StringBuilder();
        foreach (var table in Order) {
            await using var cmd = c.CreateCommand();
            cmd.CommandText = $"SELECT * FROM lab.[{table}] WHERE TenantId=@tenant ORDER BY " +
                (table == "Tenants" ? "TenantId" : "Id") + " FOR JSON PATH, INCLUDE_NULL_VALUES;";
            cmd.Parameters.AddWithValue("@tenant", tenant);
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync()) text.Append(reader.GetString(0));
            text.Append('\n');
        }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }

    public static async Task Run()
    {
        await using var lab = await LabDatabase.Create(true);
        var a = await Fixtures.SeedTenant(lab); var b = await Fixtures.SeedTenant(lab);
        var originalA = await Digest(lab.AdminDatabase, a.Tenant);
        var originalB = await Digest(lab.AdminDatabase, b.Tenant);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var restored = "JuninaTenantLab_Restore_" + Guid.NewGuid().ToString("N");
        var backup = "/var/opt/mssql/data/" + lab.Name + ".bak";
        try {
            await LabDatabase.Execute(lab.Master, $"BACKUP DATABASE [{lab.Name}] TO DISK=N'{backup}' WITH COPY_ONLY, INIT, CHECKSUM;");
            var backupMs = clock.Elapsed.TotalMilliseconds;
            await using (var admin = new SqlConnection(lab.AdminDatabase)) {
                await admin.OpenAsync(); await TenantSessionInterceptor.ConfigureAsync(admin, a.Tenant, default);
                await Execute(admin, $"UPDATE lab.Products SET Sku=N'changed' WHERE TenantId=@tenant AND Id='{a.Product}';", tenant: a.Tenant);
                await Execute(admin, $"INSERT INTO lab.Products(TenantId,Id,CompanyId,Sku) VALUES(@tenant,'{LabIds.New()}','{a.Company}',N'post-backup');", tenant: a.Tenant);
            }
            Assert.NotEqual(originalA, await Digest(lab.AdminDatabase, a.Tenant));
            string dataName, logName;
            await using (var master = new SqlConnection(lab.Master)) {
                await master.OpenAsync();
                await using var cmd = master.CreateCommand();
                cmd.CommandText = $"RESTORE FILELISTONLY FROM DISK=N'{backup}';";
                await using var reader = await cmd.ExecuteReaderAsync();
                dataName = ""; logName = "";
                while (await reader.ReadAsync()) {
                    var logical = reader.GetString(reader.GetOrdinal("LogicalName"));
                    var type = reader.GetString(reader.GetOrdinal("Type"));
                    if (type == "D") dataName = logical; else if (type == "L") logName = logical;
                }
            }
            Assert.NotEmpty(dataName); Assert.NotEmpty(logName);
            static string Quote(string s) => s.Replace("'", "''", StringComparison.Ordinal);
            await LabDatabase.Execute(lab.Master, $"RESTORE DATABASE [{restored}] FROM DISK=N'{backup}' WITH MOVE N'{Quote(dataName)}' TO N'/var/opt/mssql/data/{restored}.mdf', MOVE N'{Quote(logName)}' TO N'/var/opt/mssql/data/{restored}.ldf', CHECKSUM;");
            var restoreMs = clock.Elapsed.TotalMilliseconds - backupMs;
            var restoredCs = new SqlConnectionStringBuilder(lab.Master) { InitialCatalog = restored }.ToString();
            Assert.Equal(originalA, await Digest(restoredCs, a.Tenant));
            Assert.Equal(originalB, await Digest(lab.AdminDatabase, b.Tenant));
            var reconcileStart = clock.Elapsed.TotalMilliseconds;
            // Lab-only replacement explicitly discards post-backup changes for A.
            // Production needs a reviewed conflict and reconciliation policy.
            await using (var c = new SqlConnection(lab.AdminDatabase)) {
                await c.OpenAsync(); await TenantSessionInterceptor.ConfigureAsync(c, a.Tenant, default);
                await using var tx = (SqlTransaction)await c.BeginTransactionAsync();
                try {
                    foreach (var table in Order.Reverse())
                        await Execute(c, $"DELETE FROM lab.[{table}] WHERE TenantId=@tenant;", tx, a.Tenant);
                    foreach (var table in Order)
                        await Execute(c, $"INSERT INTO lab.[{table}] SELECT * FROM [{restored}].lab.[{table}] WHERE TenantId=@tenant;", tx, a.Tenant);
                    await tx.CommitAsync();
                } catch { await tx.RollbackAsync(); throw; }
            }
            Assert.Equal(originalA, await Digest(lab.AdminDatabase, a.Tenant));
            Assert.Equal(originalB, await Digest(lab.AdminDatabase, b.Tenant));
            var output = Environment.GetEnvironmentVariable("TENANT_LAB_BENCHMARK_PATH");
            if (!string.IsNullOrWhiteSpace(output)) {
                Directory.CreateDirectory(output);
                var metrics = System.Text.Json.JsonSerializer.Serialize(new {
                    backupMs, restoreMs, reconcileMs = clock.Elapsed.TotalMilliseconds - reconcileStart,
                    totalMs = clock.Elapsed.TotalMilliseconds, tenants = 2, restoredTenants = 1,
                    unchangedTenants = 1, logicalDigestVerified = true,
                    recoveryPoint = "backup snapshot; subsequent A changes discarded"
                });
                await File.WriteAllTextAsync(Path.Combine(output, "recovery.json"), metrics);
            }
        }
        finally {
            await LabDatabase.Execute(lab.Master, $"IF DB_ID(N'{restored}') IS NOT NULL BEGIN ALTER DATABASE [{restored}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{restored}]; END;");
        }
    }
}

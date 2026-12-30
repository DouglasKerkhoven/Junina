using System.Data;
using System.Data.Common;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Junina.TenantPersistence;

// Session configuration is performed on every logical open, before EF executes a command.
internal sealed class TenantSessionInterceptor : DbConnectionInterceptor
{
    internal const string Key = "JuninaTenantId";
    internal static async Task ConfigureAsync(DbConnection connection, Guid tenant, CancellationToken ct)
    {
        if (tenant == Guid.Empty) throw new InvalidOperationException("Missing tenant.");
        using var command = connection.CreateCommand();
        command.CommandText = "EXEC sys.sp_set_session_context @key=N'JuninaTenantId', @value=@tenant, @read_only=1;";
        var parameter = command.CreateParameter();
        parameter.ParameterName = "@tenant"; parameter.DbType = DbType.Guid; parameter.Value = tenant;
        command.Parameters.Add(parameter);
        await command.ExecuteNonQueryAsync(ct);
        command.Parameters.Clear();
        command.CommandText = "SELECT CONVERT(uniqueidentifier, SESSION_CONTEXT(N'JuninaTenantId'));";
        if (await command.ExecuteScalarAsync(ct) is not Guid actual || actual != tenant)
            throw new InvalidOperationException("Tenant session verification failed.");
    }
    private static async Task ValidateApplicationIdentityAsync(DbConnection connection, CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT CASE WHEN IS_SRVROLEMEMBER('sysadmin')=0 AND IS_MEMBER('db_owner')=0
              AND HAS_PERMS_BY_NAME(DB_NAME(),'DATABASE','ALTER ANY SECURITY POLICY')=0
              AND HAS_PERMS_BY_NAME('tenantsec','SCHEMA','ALTER')=0
              AND HAS_PERMS_BY_NAME('lab','SCHEMA','ALTER')=0 THEN 1 ELSE 0 END;
            """;
        if (Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) != 1)
            throw new InvalidOperationException("SQL application identity has unsafe privileges.");
    }
    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        if (connection is not SqlConnection) return;
        try
        {
            var tenant = ((TenantLabDbContext)eventData.Context!).TenantId;
            ValidateApplicationIdentityAsync(connection, CancellationToken.None).GetAwaiter().GetResult();
            ConfigureAsync(connection, tenant, CancellationToken.None).GetAwaiter().GetResult();
            ((TenantLabDbContext)eventData.Context!).VerifiedSqlConnectionId = ((SqlConnection)connection).ClientConnectionId;
        }
        catch { ((TenantLabDbContext)eventData.Context!).Record(TenantPersistenceSignal.SessionFailed); connection.Close(); throw; }
    }
    public override async Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        if (connection is not SqlConnection) return;
        try {
            var db = (TenantLabDbContext)eventData.Context!;
            await ValidateApplicationIdentityAsync(connection, cancellationToken);
            await ConfigureAsync(connection, db.TenantId, cancellationToken);
            db.VerifiedSqlConnectionId = ((SqlConnection)connection).ClientConnectionId;
        }
        catch { ((TenantLabDbContext)eventData.Context!).Record(TenantPersistenceSignal.SessionFailed); await connection.CloseAsync(); throw; }
    }
}

public static class LabRlsSql
{
    // Only fixed, application-owned identifiers are interpolated. Run with the provisioning identity.
    public static readonly string[] Tables = ["Tenants", "Companies", "Establishments", "Products", "Stocks",
        "Events", "Sales", "SaleItems", "Payments", "Idempotency"];
    public const string CreateSchema = "CREATE SCHEMA tenantsec AUTHORIZATION dbo;";
    public const string CreateFunction = """
        CREATE FUNCTION tenantsec.allowed(@TenantId uniqueidentifier)
        RETURNS TABLE WITH SCHEMABINDING AS RETURN
        SELECT 1 AS allowed WHERE @TenantId = CONVERT(uniqueidentifier, SESSION_CONTEXT(N'JuninaTenantId'));
        """;
    public static string CreatePolicy => "CREATE SECURITY POLICY tenantsec.TenantPolicy " +
        string.Join(", ", Tables.SelectMany(table => new[] {
            $"ADD FILTER PREDICATE tenantsec.allowed(TenantId) ON lab.[{table}]",
            $"ADD BLOCK PREDICATE tenantsec.allowed(TenantId) ON lab.[{table}] AFTER INSERT",
            $"ADD BLOCK PREDICATE tenantsec.allowed(TenantId) ON lab.[{table}] AFTER UPDATE"
        })) + " WITH (STATE=ON, SCHEMABINDING=ON);";
}

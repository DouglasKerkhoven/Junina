using System.Data;
using System.Diagnostics;
using System.Xml.Linq;
using Junina.TenantPersistence;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;

namespace Junina.TenantPersistence.Tests;

internal static class LabMeasurements
{
    public static async Task<object> Plan(LabDatabase lab, Guid tenant, Guid id)
    {
        if (lab.Sql) {
            await using var c = new SqlConnection(lab.AdminDatabase); await c.OpenAsync();
            await TenantSessionInterceptor.ConfigureAsync(c, tenant, default);
            await using var cmd = c.CreateCommand();
            cmd.CommandText = "SET STATISTICS XML ON;"; await cmd.ExecuteNonQueryAsync();
            try {
                cmd.CommandText = "SELECT Id FROM lab.Products WHERE TenantId=@tenant AND Id=@id;";
                cmd.Parameters.AddWithValue("@tenant", tenant); cmd.Parameters.AddWithValue("@id", id);
                string? xml = null;
                await using (var reader = await cmd.ExecuteReaderAsync()) {
                    do {
                        while (await reader.ReadAsync()) {
                            var value = reader.GetValue(0).ToString();
                            if (value?.Contains("ShowPlanXML", StringComparison.Ordinal) == true) xml = value;
                        }
                    } while (await reader.NextResultAsync());
                }
                var doc = XDocument.Parse(xml ?? throw new InvalidOperationException("Execution plan was not returned."));
                var ops = doc.Descendants().Where(x => x.Name.LocalName == "RelOp")
                    .Select(x => (string?)x.Attribute("PhysicalOp")).Distinct().ToArray();
                var indexes = doc.Descendants().Where(x => x.Name.LocalName == "Object")
                    .Select(x => (string?)x.Attribute("Index")).Where(x => x is not null).Distinct().ToArray();
                return new { operators = ops, indexes };
            } finally {
                cmd.Parameters.Clear(); cmd.CommandText = "SET STATISTICS XML OFF;"; await cmd.ExecuteNonQueryAsync();
            }
        }
        await using var sqlite = new SqliteConnection(lab.Connection); await sqlite.OpenAsync();
        await using var query = sqlite.CreateCommand();
        query.CommandText = "EXPLAIN QUERY PLAN SELECT Id FROM Products WHERE TenantId=$tenant AND Id=$id;";
        query.Parameters.AddWithValue("$tenant", tenant); query.Parameters.AddWithValue("$id", id);
        var plans = new List<string>();
        await using var sqliteReader = await query.ExecuteReaderAsync();
        while (await sqliteReader.ReadAsync()) plans.Add(sqliteReader.GetString(3));
        return new { operators = plans };
    }

    public static async Task<double[]> SessionSetup(LabDatabase lab, Guid tenant)
    {
        var times = new List<double>();
        for (int i = 0; i < 20; i++) {
            var sw = Stopwatch.StartNew();
            if (lab.Sql) {
                await using var c = new SqlConnection(lab.Connection); await c.OpenAsync();
                await TenantSessionInterceptor.ConfigureAsync(c, tenant, default);
            } else {
                await using var c = new SqliteConnection(lab.Connection); await c.OpenAsync();
            }
            times.Add(sw.Elapsed.TotalMilliseconds);
        }
        return times.Order().ToArray();
    }
}

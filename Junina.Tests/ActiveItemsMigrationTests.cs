using curitibano.microservico.junina.Infra;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace curitibano.microservico.junina.Tests;

public sealed class ActiveItemsMigrationTests
{
    [Fact]
    public async Task UpgradeLegacySqlite_PreservesHistoryAndRestrictsDelete()
    {
        var path = Path.Combine(Path.GetTempPath(), $"junina-migration-{Guid.NewGuid():N}.db");
        try
        {
            var connectionString = new SqliteConnectionStringBuilder { DataSource = path, ForeignKeys = true }.ToString();
            await using (var connection = new SqliteConnection(connectionString))
            {
                await connection.OpenAsync();
                await using var command = connection.CreateCommand();
                command.CommandText = """
                    CREATE TABLE "Itens" ("Id" INTEGER NOT NULL CONSTRAINT "PK_Itens" PRIMARY KEY AUTOINCREMENT, "Descricao" TEXT NOT NULL, "Valor" TEXT NOT NULL, "Quantidade" INTEGER NOT NULL);
                    CREATE TABLE "Venda" ("Id" INTEGER NOT NULL CONSTRAINT "PK_Venda" PRIMARY KEY AUTOINCREMENT, "ItemId" INTEGER NOT NULL, "DataVenda" TEXT NOT NULL, "Quantidade" INTEGER NOT NULL, "ValorTotal" TEXT NOT NULL, "FormaId" INTEGER NOT NULL, CONSTRAINT "FK_Venda_Itens_ItemId" FOREIGN KEY ("ItemId") REFERENCES "Itens" ("Id") ON DELETE CASCADE);
                    CREATE INDEX "IX_Venda_ItemId" ON "Venda" ("ItemId");
                    CREATE TABLE "IdempotencyRecords" ("Id" INTEGER NOT NULL CONSTRAINT "PK_IdempotencyRecords" PRIMARY KEY AUTOINCREMENT, "IdempotencyKey" TEXT NOT NULL, "RequestHash" TEXT NOT NULL, "ResponseBody" TEXT NOT NULL, "ResponseStatusCode" INTEGER NOT NULL, "CreatedAtUtc" TEXT NOT NULL);
                    CREATE UNIQUE INDEX "IX_IdempotencyRecords_IdempotencyKey" ON "IdempotencyRecords" ("IdempotencyKey");
                    CREATE TABLE "__EFMigrationsHistory" ("MigrationId" TEXT NOT NULL CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY, "ProductVersion" TEXT NOT NULL);
                    INSERT INTO "__EFMigrationsHistory" VALUES ('20250519182756_Inicial','10.0.16'),('20250520141913_mig-001','10.0.16'),('20250520143343_mig-002','10.0.16'),('20250527164940_mig-003','10.0.16'),('20261223170000_AddIdempotencyRecords','10.0.16');
                    INSERT INTO "Itens" VALUES (7,'Milho','8.5',12),(8,'Pinhão','5.25',20),(9,'Quentão','10',8);
                    INSERT INTO "Venda" VALUES (21,7,'2025-05-20 12:00:00',2,'17',1),(22,8,'2025-05-21 13:30:00',3,'15.75',2);
                    """;
                await command.ExecuteNonQueryAsync();
            }

            var options = new DbContextOptionsBuilder<JuninaDbContext>().UseSqlite(connectionString).Options;
            await using (var context = new JuninaDbContext(options))
            {
                await context.Database.MigrateAsync();
                Assert.Equal(3, await context.Itens.CountAsync());
                Assert.Equal(2, await context.Venda.CountAsync());
                Assert.All(await context.Itens.ToListAsync(), item => Assert.True(item.Ativo));
                Assert.Equal(new[] { 7, 8, 9 }, await context.Itens.OrderBy(i => i.Id).Select(i => i.Id).ToArrayAsync());
                Assert.Equal(new[] { 21, 22 }, await context.Venda.OrderBy(v => v.Id).Select(v => v.Id).ToArrayAsync());
                Assert.Equal(2, await context.Venda.Include(v => v.Item).CountAsync(v => !v.Item.Ativo == false));

                var fk = await ReadForeignKeyAsync(context);
                Assert.Contains(fk, row => row.Contains("NO ACTION", StringComparison.OrdinalIgnoreCase));
                Assert.Empty(await context.Database.SqlQueryRaw<int>("PRAGMA foreign_key_check;").ToListAsync());

                var record = await context.Database.GetDbConnection().CreateCommand().ExecuteNonQueryAsync();
                Assert.Equal(0, record);
            }
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    private static async Task<List<string>> ReadForeignKeyAsync(JuninaDbContext context)
    {
        var result = new List<string>();
        await using var command = context.Database.GetDbConnection().CreateCommand();
        command.CommandText = "PRAGMA foreign_key_list('Venda');";
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync()) result.Add(reader.GetString(6));
        return result;
    }
}
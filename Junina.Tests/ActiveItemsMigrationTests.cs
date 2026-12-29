using curitibano.microservico.junina.Infra;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace curitibano.microservico.junina.Tests;

public sealed class ActiveItemsMigrationTests
{
    private sealed record ItemRow(int Id, string Descricao, decimal Valor, int Quantidade, bool Ativo);
    private sealed record VendaRow(int Id, int ItemId, string DataVenda, int Quantidade, decimal ValorTotal, int FormaId);

    [Fact]
    public async Task UpgradeLegacySqlite_PreservesAllDataAndEnforcesConstraints()
    {
        var path = Path.Combine(Path.GetTempPath(), $"junina-migration-{Guid.NewGuid():N}.db");
        var cs = new SqliteConnectionStringBuilder { DataSource = path, ForeignKeys = true, Pooling = false }.ToString();
        try
        {
            await using (var db = new SqliteConnection(cs))
            {
                await db.OpenAsync();
                await using var cmd = db.CreateCommand();
                cmd.CommandText = """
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
                await cmd.ExecuteNonQueryAsync();
            }

            var beforeItems = new[] { new ItemRow(7,"Milho",8.5m,12,true), new ItemRow(8,"Pinhão",5.25m,20,true), new ItemRow(9,"Quentão",10m,8,true) };
            var beforeSales = new[] { new VendaRow(21,7,"2025-05-20 12:00:00",2,17m,1), new VendaRow(22,8,"2025-05-21 13:30:00",3,15.75m,2) };
            var options = new DbContextOptionsBuilder<JuninaDbContext>().UseSqlite(cs).Options;
            await using var context = new JuninaDbContext(options);
            await context.Database.MigrateAsync();
            await context.Database.OpenConnectionAsync();

            var items = await context.Itens.OrderBy(x => x.Id).Select(x => new ItemRow(x.Id,x.Descricao,x.Valor,x.Quantidade,x.Ativo)).ToArrayAsync();
            var sales = await context.Venda.OrderBy(x => x.Id).Select(x => new VendaRow(x.Id,x.ItemId,x.DataVenda.ToString("yyyy-MM-dd HH:mm:ss"),x.Quantidade,x.ValorTotal,x.FormaId)).ToArrayAsync();
            Assert.Equal(beforeItems, items);
            Assert.Equal(beforeSales, sales);

            var fkRows = await ReadPragmaAsync(context, "PRAGMA foreign_key_list('Venda');", 7);
            Assert.Contains(fkRows, row => row[2] == "Itens" && row[3] == "ItemId" && row[4] == "Id" && row[6] == "NO ACTION");

            var foreignKeyProblems = await ReadPragmaAsync(context, "PRAGMA foreign_key_check;", 4);
            Assert.Empty(foreignKeyProblems);

            var indexes = await ReadPragmaAsync(context, "PRAGMA index_list('IdempotencyRecords');", 5);
            Assert.Contains(indexes, row => row[1] == "IX_IdempotencyRecords_IdempotencyKey" && row[2] == "1");

            await using (var duplicate = context.Database.GetDbConnection().CreateCommand())
            {
                duplicate.CommandText = """INSERT INTO "IdempotencyRecords" ("IdempotencyKey","RequestHash","ResponseBody","ResponseStatusCode","CreatedAtUtc") VALUES ('duplicate-key','a','{}',200,'2026-01-01'),('duplicate-key','b','{}',200,'2026-01-01');""";
                await Assert.ThrowsAsync<SqliteException>(() => duplicate.ExecuteNonQueryAsync());
            }

            await using (var delete = context.Database.GetDbConnection().CreateCommand())
            {
                delete.CommandText = """DELETE FROM "Itens" WHERE "Id" = 7;""";
                await Assert.ThrowsAsync<SqliteException>(() => delete.ExecuteNonQueryAsync());
            }
            Assert.NotNull(await context.Itens.FindAsync(7));
            Assert.NotNull(await context.Venda.FindAsync(21));

            await context.Database.MigrateAsync("20261223170000_AddIdempotencyRecords");
            var columnsAfterDown = await ReadPragmaAsync(context, "PRAGMA table_info('Itens');", 6);
            Assert.DoesNotContain(columnsAfterDown, row => row[1] == "Ativo");
            var fkAfterDown = await ReadPragmaAsync(context, "PRAGMA foreign_key_list('Venda');", 7);
            Assert.Contains(fkAfterDown, row => row[2] == "Itens" && row[3] == "ItemId" && row[4] == "Id" && row[6] == "CASCADE");
            var itemRowsAfterDown = await ReadPragmaAsync(context, "SELECT Id,Descricao,Valor,Quantidade FROM \"Itens\" ORDER BY Id;", 4);
            Assert.Equal(new[] { new[] { "7", "Milho", "8.5", "12" }, new[] { "8", "Pinhão", "5.25", "20" }, new[] { "9", "Quentão", "10", "8" } }, itemRowsAfterDown);
            var saleRowsAfterDown = await ReadPragmaAsync(context, "SELECT Id,ItemId,DataVenda,Quantidade,ValorTotal,FormaId FROM \"Venda\" ORDER BY Id;", 6);
            Assert.Equal(new[] { new[] { "21", "7", "2025-05-20 12:00:00", "2", "17", "1" }, new[] { "22", "8", "2025-05-21 13:30:00", "3", "15.75", "2" } }, saleRowsAfterDown);
            Assert.Empty(await ReadPragmaAsync(context, "PRAGMA foreign_key_check;", 4));
            await using var cascadeDelete = context.Database.GetDbConnection().CreateCommand();
            cascadeDelete.CommandText = "DELETE FROM \"Itens\" WHERE \"Id\" = 7;";
            Assert.Equal(1, await cascadeDelete.ExecuteNonQueryAsync());
            Assert.Equal("0", Assert.Single(await ReadPragmaAsync(context, "SELECT COUNT(*) FROM \"Venda\" WHERE \"ItemId\" = 7;", 1))[0]);
            Assert.Empty(await ReadPragmaAsync(context, "PRAGMA foreign_key_check;", 4));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    private static async Task<List<string[]>> ReadPragmaAsync(JuninaDbContext context, string sql, int fields)
    {
        var rows = new List<string[]>();
        await using var command = context.Database.GetDbConnection().CreateCommand();
        command.CommandText = sql;
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var row = new string[fields];
            for (var i = 0; i < fields; i++) row[i] = Convert.ToString(reader.GetValue(i)) ?? string.Empty;
            rows.Add(row);
        }
        return rows;
    }
}
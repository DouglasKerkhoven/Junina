using curitibano.microservico.junina.Infra;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace curitibano.microservico.junina.Migrations;

[DbContext(typeof(JuninaDbContext))]
[Migration("20261223183000_ActiveItemsRestrictSalesDelete")]
public partial class ActiveItemsRestrictSalesDelete : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "Ativo",
            table: "Itens",
            type: "INTEGER",
            nullable: false,
            defaultValue: true);

        migrationBuilder.Sql("""
            CREATE TABLE "Venda_new" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_Venda" PRIMARY KEY AUTOINCREMENT,
                "ItemId" INTEGER NOT NULL,
                "DataVenda" TEXT NOT NULL,
                "Quantidade" INTEGER NOT NULL,
                "ValorTotal" TEXT NOT NULL,
                "FormaId" INTEGER NOT NULL,
                CONSTRAINT "FK_Venda_Itens_ItemId" FOREIGN KEY ("ItemId") REFERENCES "Itens" ("Id") ON DELETE NO ACTION
            );
            INSERT INTO "Venda_new" ("Id","ItemId","DataVenda","Quantidade","ValorTotal","FormaId")
                SELECT "Id","ItemId","DataVenda","Quantidade","ValorTotal","FormaId" FROM "Venda";
            DROP TABLE "Venda";
            ALTER TABLE "Venda_new" RENAME TO "Venda";
            CREATE INDEX "IX_Venda_ItemId" ON "Venda" ("ItemId");
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE "Venda_new" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_Venda" PRIMARY KEY AUTOINCREMENT,
                "ItemId" INTEGER NOT NULL,
                "DataVenda" TEXT NOT NULL,
                "Quantidade" INTEGER NOT NULL,
                "ValorTotal" TEXT NOT NULL,
                "FormaId" INTEGER NOT NULL,
                CONSTRAINT "FK_Venda_Itens_ItemId" FOREIGN KEY ("ItemId") REFERENCES "Itens" ("Id") ON DELETE NO ACTION
            );
            INSERT INTO "Venda_new" ("Id","ItemId","DataVenda","Quantidade","ValorTotal","FormaId")
                SELECT "Id","ItemId","DataVenda","Quantidade","ValorTotal","FormaId" FROM "Venda";
            DROP TABLE "Venda";
            ALTER TABLE "Venda_new" RENAME TO "Venda";
            CREATE INDEX "IX_Venda_ItemId" ON "Venda" ("ItemId");
            """);

        migrationBuilder.Sql("""ALTER TABLE "Itens" DROP COLUMN "Ativo";""");
        migrationBuilder.Sql("""
            CREATE TABLE "Venda_new" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_Venda" PRIMARY KEY AUTOINCREMENT,
                "ItemId" INTEGER NOT NULL,
                "DataVenda" TEXT NOT NULL,
                "Quantidade" INTEGER NOT NULL,
                "ValorTotal" TEXT NOT NULL,
                "FormaId" INTEGER NOT NULL,
                CONSTRAINT "FK_Venda_Itens_ItemId" FOREIGN KEY ("ItemId") REFERENCES "Itens" ("Id") ON DELETE CASCADE
            );
            INSERT INTO "Venda_new" ("Id","ItemId","DataVenda","Quantidade","ValorTotal","FormaId")
                SELECT "Id","ItemId","DataVenda","Quantidade","ValorTotal","FormaId" FROM "Venda";
            DROP TABLE "Venda";
            ALTER TABLE "Venda_new" RENAME TO "Venda";
            CREATE INDEX "IX_Venda_ItemId" ON "Venda" ("ItemId");
            """);
    }
}
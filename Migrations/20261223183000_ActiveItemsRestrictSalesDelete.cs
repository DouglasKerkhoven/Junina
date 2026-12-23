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

        migrationBuilder.DropForeignKey(
            name: "FK_Venda_Itens_ItemId",
            table: "Venda");

        migrationBuilder.AddForeignKey(
            name: "FK_Venda_Itens_ItemId",
            table: "Venda",
            column: "ItemId",
            principalTable: "Itens",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_Venda_Itens_ItemId",
            table: "Venda");

        migrationBuilder.AddForeignKey(
            name: "FK_Venda_Itens_ItemId",
            table: "Venda",
            column: "ItemId",
            principalTable: "Itens",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.DropColumn(
            name: "Ativo",
            table: "Itens");
    }
}
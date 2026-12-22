using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tarsys.Backoffice.Infrastructure.Persistence.Gestao.Migrations
{
    /// <inheritdoc />
    public partial class AdicionarPrefixoProduto : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PrefixoModulo",
                schema: "gestao",
                table: "ProdutoTarsys",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            migrationBuilder.UpdateData(
                schema: "gestao",
                table: "ProdutoTarsys",
                keyColumn: "Codigo",
                keyValue: "BACKOFFICE",
                column: "PrefixoModulo",
                value: "BACKOFFICE.");

            migrationBuilder.UpdateData(
                schema: "gestao",
                table: "ProdutoTarsys",
                keyColumn: "Codigo",
                keyValue: "CRM",
                column: "PrefixoModulo",
                value: "CRM.");

            migrationBuilder.UpdateData(
                schema: "gestao",
                table: "ProdutoTarsys",
                keyColumn: "Codigo",
                keyValue: "TARSYSBOT",
                column: "PrefixoModulo",
                value: "BOT.");

            migrationBuilder.CreateIndex(
                name: "IX_ProdutoTarsys_PrefixoModulo",
                schema: "gestao",
                table: "ProdutoTarsys",
                column: "PrefixoModulo",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Reaplicar o Up com 2+ produtos novos colide no índice único do prefixo do módulo.
            migrationBuilder.DropIndex(
                name: "IX_ProdutoTarsys_PrefixoModulo",
                schema: "gestao",
                table: "ProdutoTarsys");

            migrationBuilder.DropColumn(
                name: "PrefixoModulo",
                schema: "gestao",
                table: "ProdutoTarsys");
        }
    }
}

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tarsys.Backoffice.Infrastructure.Persistence.Gestao.Migrations
{
    /// <inheritdoc />
    public partial class AdicionarPerfilSessaoProduto : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ColaboradorMaximoHoras",
                schema: "gestao",
                table: "ProdutoTarsys",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ColaboradorOciosoMinutos",
                schema: "gestao",
                table: "ProdutoTarsys",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PrivilegiadaMaximoHoras",
                schema: "gestao",
                table: "ProdutoTarsys",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PrivilegiadaOciosoMinutos",
                schema: "gestao",
                table: "ProdutoTarsys",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TokenAcessoMinutos",
                schema: "gestao",
                table: "ProdutoTarsys",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ColaboradorMaximoHoras",
                schema: "gestao",
                table: "ProdutoTarsys");

            migrationBuilder.DropColumn(
                name: "ColaboradorOciosoMinutos",
                schema: "gestao",
                table: "ProdutoTarsys");

            migrationBuilder.DropColumn(
                name: "PrivilegiadaMaximoHoras",
                schema: "gestao",
                table: "ProdutoTarsys");

            migrationBuilder.DropColumn(
                name: "PrivilegiadaOciosoMinutos",
                schema: "gestao",
                table: "ProdutoTarsys");

            migrationBuilder.DropColumn(
                name: "TokenAcessoMinutos",
                schema: "gestao",
                table: "ProdutoTarsys");
        }
    }
}

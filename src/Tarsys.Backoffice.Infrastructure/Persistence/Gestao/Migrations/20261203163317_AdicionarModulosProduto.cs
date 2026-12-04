using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Tarsys.Backoffice.Infrastructure.Persistence.Gestao.Migrations
{
    /// <inheritdoc />
    public partial class AdicionarModulosProduto : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Modulo",
                schema: "gestao",
                columns: table => new
                {
                    Codigo = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Produto = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Nome = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Ordem = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Modulo", x => x.Codigo);
                    table.CheckConstraint("CK_Modulo_Codigo", "\"Codigo\" ~ '^(CRM|BOT)[.][A-Z_]+$'");
                    table.ForeignKey(
                        name: "FK_Modulo_ProdutoTarsys_Produto",
                        column: x => x.Produto,
                        principalSchema: "gestao",
                        principalTable: "ProdutoTarsys",
                        principalColumn: "Codigo",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                schema: "gestao",
                table: "Modulo",
                columns: new[] { "Codigo", "Nome", "Ordem", "Produto" },
                values: new object[,]
                {
                    { "BOT.ATENDIMENTO", "Atendimento", 2, "TARSYSBOT" },
                    { "BOT.AUTOMACOES", "Automações", 3, "TARSYSBOT" },
                    { "BOT.CAMPANHAS", "Campanhas", 4, "TARSYSBOT" },
                    { "BOT.CORE", "Núcleo", 1, "TARSYSBOT" },
                    { "BOT.FLUXOS", "Fluxos", 5, "TARSYSBOT" },
                    { "CRM.CORE", "Núcleo", 1, "CRM" },
                    { "CRM.FUNIL", "Funil", 4, "CRM" },
                    { "CRM.IMPORTACAO", "Importação", 3, "CRM" },
                    { "CRM.INTERACOES", "Interações", 5, "CRM" },
                    { "CRM.VENDA_RAPIDA", "Venda rápida", 2, "CRM" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_Modulo_Produto_Ordem",
                schema: "gestao",
                table: "Modulo",
                columns: new[] { "Produto", "Ordem" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Modulo",
                schema: "gestao");
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tarsys.Backoffice.Infrastructure.Persistence.Gestao.Migrations
{
    /// <inheritdoc />
    public partial class AdicionarLicencas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Licenca",
                schema: "gestao",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uuid", nullable: false),
                    Produto = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Plano = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ValidaDe = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ValidaAte = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CriadaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    AlteradaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Licenca", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Licenca_Empresa_EmpresaId",
                        column: x => x.EmpresaId,
                        principalSchema: "gestao",
                        principalTable: "Empresa",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Licenca_ProdutoTarsys_Produto",
                        column: x => x.Produto,
                        principalSchema: "gestao",
                        principalTable: "ProdutoTarsys",
                        principalColumn: "Codigo",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Licenca_Produto",
                schema: "gestao",
                table: "Licenca",
                column: "Produto");

            migrationBuilder.CreateIndex(
                name: "IX_Licenca_Vigente",
                schema: "gestao",
                table: "Licenca",
                columns: new[] { "EmpresaId", "Produto" },
                unique: true,
                filter: "\"Status\" <> 'Cancelada'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Licenca",
                schema: "gestao");
        }
    }
}

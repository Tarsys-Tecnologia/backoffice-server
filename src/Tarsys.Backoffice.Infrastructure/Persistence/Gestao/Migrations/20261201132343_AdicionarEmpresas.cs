using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Tarsys.Backoffice.Infrastructure.Persistence.Gestao.Migrations
{
    /// <inheritdoc />
    public partial class AdicionarEmpresas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Empresa",
                schema: "gestao",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Codigo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Nome = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    NomeFantasia = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    Documento = table.Column<string>(type: "character varying(14)", maxLength: 14, nullable: true),
                    ContatoNome = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    ContatoEmail = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: true),
                    ContatoTelefone = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    FusoHorario = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Segmento = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    CriadaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Empresa", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ProdutoTarsys",
                schema: "gestao",
                columns: table => new
                {
                    Codigo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Nome = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Licenciavel = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProdutoTarsys", x => x.Codigo);
                });

            migrationBuilder.CreateTable(
                name: "Unidade",
                schema: "gestao",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uuid", nullable: false),
                    Nome = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    NomeNormalizado = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Ativa = table.Column<bool>(type: "boolean", nullable: false),
                    CriadaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Unidade", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Unidade_Empresa_EmpresaId",
                        column: x => x.EmpresaId,
                        principalSchema: "gestao",
                        principalTable: "Empresa",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                schema: "gestao",
                table: "Empresa",
                columns: new[] { "Id", "Codigo", "ContatoEmail", "ContatoNome", "ContatoTelefone", "CriadaEm", "Documento", "FusoHorario", "Nome", "NomeFantasia", "Segmento", "Status" },
                values: new object[] { new Guid("0193a100-0000-7000-8000-000000000001"), "TARSYS", null, null, null, new DateTimeOffset(new DateTime(2026, 12, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, "America/Araguaina", "Tarsys Tecnologia", null, null, "Ativa" });

            migrationBuilder.InsertData(
                schema: "gestao",
                table: "ProdutoTarsys",
                columns: new[] { "Codigo", "Licenciavel", "Nome" },
                values: new object[,]
                {
                    { "BACKOFFICE", false, "Backoffice" },
                    { "CRM", true, "Tarsys CRM" },
                    { "TARSYSBOT", true, "TarsysBot" }
                });

            migrationBuilder.InsertData(
                schema: "gestao",
                table: "Unidade",
                columns: new[] { "Id", "Ativa", "CriadaEm", "EmpresaId", "Nome", "NomeNormalizado" },
                values: new object[] { new Guid("0193a100-0000-7000-8000-000000000002"), true, new DateTimeOffset(new DateTime(2026, 12, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), new Guid("0193a100-0000-7000-8000-000000000001"), "Matriz", "matriz" });

            migrationBuilder.CreateIndex(
                name: "IX_Empresa_Codigo",
                schema: "gestao",
                table: "Empresa",
                column: "Codigo",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Unidade_EmpresaId_NomeNormalizado",
                schema: "gestao",
                table: "Unidade",
                columns: new[] { "EmpresaId", "NomeNormalizado" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ProdutoTarsys",
                schema: "gestao");

            migrationBuilder.DropTable(
                name: "Unidade",
                schema: "gestao");

            migrationBuilder.DropTable(
                name: "Empresa",
                schema: "gestao");
        }
    }
}

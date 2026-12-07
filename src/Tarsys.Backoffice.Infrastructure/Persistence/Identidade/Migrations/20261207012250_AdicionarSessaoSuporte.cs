using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tarsys.Backoffice.Infrastructure.Persistence.Identidade.Migrations
{
    /// <inheritdoc />
    public partial class AdicionarSessaoSuporte : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "SessaoSuporteId",
                schema: "identidade",
                table: "RegistroAutenticacao",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "SessaoSuporte",
                schema: "identidade",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    StaffAcessoId = table.Column<Guid>(type: "uuid", nullable: false),
                    StaffNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uuid", nullable: false),
                    Produto = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Motivo = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    IniciadaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    FimPrevisto = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    EncerradaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    EncerradaPorAcessoId = table.Column<Guid>(type: "uuid", nullable: true),
                    EncerradaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    MotivoEncerramento = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SessaoSuporte", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SessaoSuporte_Acesso_StaffAcessoId",
                        column: x => x.StaffAcessoId,
                        principalSchema: "identidade",
                        principalTable: "Acesso",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RegistroAutenticacao_SessaoSuporteId",
                schema: "identidade",
                table: "RegistroAutenticacao",
                column: "SessaoSuporteId");

            migrationBuilder.CreateIndex(
                name: "IX_SessaoSuporte_EmpresaId_IniciadaEm",
                schema: "identidade",
                table: "SessaoSuporte",
                columns: new[] { "EmpresaId", "IniciadaEm" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "IX_SessaoSuporte_StaffAcessoId_EmpresaId_Produto",
                schema: "identidade",
                table: "SessaoSuporte",
                columns: new[] { "StaffAcessoId", "EmpresaId", "Produto" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SessaoSuporte",
                schema: "identidade");

            migrationBuilder.DropIndex(
                name: "IX_RegistroAutenticacao_SessaoSuporteId",
                schema: "identidade",
                table: "RegistroAutenticacao");

            migrationBuilder.DropColumn(
                name: "SessaoSuporteId",
                schema: "identidade",
                table: "RegistroAutenticacao");
        }
    }
}

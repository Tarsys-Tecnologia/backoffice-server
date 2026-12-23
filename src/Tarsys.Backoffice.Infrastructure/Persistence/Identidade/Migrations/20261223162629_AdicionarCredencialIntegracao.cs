using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tarsys.Backoffice.Infrastructure.Persistence.Identidade.Migrations
{
    /// <inheritdoc />
    public partial class AdicionarCredencialIntegracao : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CredencialIntegracao",
                schema: "identidade",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uuid", nullable: false),
                    Produto = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ClientId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Descricao = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    CriadaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CriadaPor = table.Column<Guid>(type: "uuid", nullable: true),
                    RevogadaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RevogadaPor = table.Column<Guid>(type: "uuid", nullable: true),
                    SegredoTrocadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CredencialIntegracao", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CredencialIntegracao_ClientId",
                schema: "identidade",
                table: "CredencialIntegracao",
                column: "ClientId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CredencialIntegracao_EmpresaId",
                schema: "identidade",
                table: "CredencialIntegracao",
                column: "EmpresaId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CredencialIntegracao",
                schema: "identidade");
        }
    }
}

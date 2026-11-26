using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tarsys.Backoffice.Infrastructure.Persistence.Comum.Migrations
{
    /// <inheritdoc />
    public partial class InicialComum : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "comum");

            migrationBuilder.CreateTable(
                name: "Auditoria",
                schema: "comum",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OcorreuEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uuid", nullable: true),
                    UsuarioId = table.Column<Guid>(type: "uuid", nullable: true),
                    UsuarioNome = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Ator = table.Column<string>(type: "jsonb", nullable: true),
                    Entidade = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    EntidadeId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Acao = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Antes = table.Column<string>(type: "jsonb", nullable: true),
                    Depois = table.Column<string>(type: "jsonb", nullable: true),
                    CorrelationId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Auditoria", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "OutboxMensagem",
                schema: "comum",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Tipo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Destino = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    EventType = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Versao = table.Column<int>(type: "integer", nullable: true),
                    EmpresaId = table.Column<Guid>(type: "uuid", nullable: true),
                    Conteudo = table.Column<string>(type: "text", nullable: false),
                    CorrelationId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CriadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Tentativas = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    ProximaTentativaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    BloqueadoAte = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    BloqueadoPor = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    ProcessadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    UltimoErro = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OutboxMensagem", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Auditoria_EmpresaId_OcorreuEm",
                schema: "comum",
                table: "Auditoria",
                columns: new[] { "EmpresaId", "OcorreuEm" });

            migrationBuilder.CreateIndex(
                name: "IX_Auditoria_Entidade_EntidadeId_OcorreuEm",
                schema: "comum",
                table: "Auditoria",
                columns: new[] { "Entidade", "EntidadeId", "OcorreuEm" });

            migrationBuilder.CreateIndex(
                name: "IX_Auditoria_OcorreuEm",
                schema: "comum",
                table: "Auditoria",
                column: "OcorreuEm");

            migrationBuilder.CreateIndex(
                name: "IX_OutboxMensagem_Fila",
                schema: "comum",
                table: "OutboxMensagem",
                column: "ProximaTentativaEm",
                filter: "\"Status\" = 'Pendente'");

            migrationBuilder.CreateIndex(
                name: "IX_OutboxMensagem_Status_ProcessadoEm",
                schema: "comum",
                table: "OutboxMensagem",
                columns: new[] { "Status", "ProcessadoEm" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Auditoria",
                schema: "comum");

            migrationBuilder.DropTable(
                name: "OutboxMensagem",
                schema: "comum");
        }
    }
}

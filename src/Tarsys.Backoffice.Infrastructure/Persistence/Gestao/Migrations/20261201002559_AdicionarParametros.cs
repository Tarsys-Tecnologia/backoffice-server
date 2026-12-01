using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Tarsys.Backoffice.Infrastructure.Persistence.Gestao.Migrations
{
    /// <inheritdoc />
    public partial class AdicionarParametros : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "gestao");

            migrationBuilder.CreateTable(
                name: "ParametroDefinicao",
                schema: "gestao",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Chave = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Tipo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ValorPadrao = table.Column<string>(type: "jsonb", nullable: false),
                    Modulo = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    EscoposPermitidos = table.Column<string[]>(type: "varchar(20)[]", nullable: false),
                    Descricao = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Minimo = table.Column<decimal>(type: "numeric", nullable: true),
                    Maximo = table.Column<decimal>(type: "numeric", nullable: true),
                    ValoresPermitidos = table.Column<string>(type: "jsonb", nullable: true),
                    SomenteStaff = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ParametroDefinicao", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ParametroValor",
                schema: "gestao",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DefinicaoId = table.Column<Guid>(type: "uuid", nullable: false),
                    Escopo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    EscopoId = table.Column<Guid>(type: "uuid", nullable: false),
                    Valor = table.Column<string>(type: "jsonb", nullable: false),
                    AlteradoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ParametroValor", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ParametroValor_ParametroDefinicao_DefinicaoId",
                        column: x => x.DefinicaoId,
                        principalSchema: "gestao",
                        principalTable: "ParametroDefinicao",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                schema: "gestao",
                table: "ParametroDefinicao",
                columns: new[] { "Id", "Chave", "Descricao", "EscoposPermitidos", "Maximo", "Minimo", "Modulo", "SomenteStaff", "Tipo", "ValorPadrao", "ValoresPermitidos" },
                values: new object[,]
                {
                    { new Guid("0193a000-0000-7000-8000-000000000001"), "auth.tokenAcesso.minutos", "Validade do access token, em minutos.", new[] { "Sistema", "Empresa" }, 15m, 5m, "BACKOFFICE.AUTH", true, "int", "10", null },
                    { new Guid("0193a000-0000-7000-8000-000000000002"), "auth.sessao.colaborador.maximoHoras", "Duração máxima da sessão do Colaborador (o turno), em horas.", new[] { "Sistema", "Empresa" }, 16m, 1m, "BACKOFFICE.AUTH", true, "int", "12", null },
                    { new Guid("0193a000-0000-7000-8000-000000000003"), "auth.sessao.colaborador.ociosoMinutos", "Tempo sem renovar o token até a sessão do Colaborador cair, em minutos.", new[] { "Sistema", "Empresa" }, 240m, 5m, "BACKOFFICE.AUTH", true, "int", "120", null },
                    { new Guid("0193a000-0000-7000-8000-000000000004"), "auth.sessao.privilegiada.maximoHoras", "Duração máxima da sessão de Administrador, Gerente e Staff, em horas.", new[] { "Sistema", "Empresa" }, 12m, 1m, "BACKOFFICE.AUTH", true, "int", "12", null },
                    { new Guid("0193a000-0000-7000-8000-000000000005"), "auth.sessao.privilegiada.ociosoMinutos", "Tempo sem renovar o token até a sessão privilegiada cair, em minutos.", new[] { "Sistema", "Empresa" }, 60m, 5m, "BACKOFFICE.AUTH", true, "int", "30", null },
                    { new Guid("0193a000-0000-7000-8000-000000000006"), "auth.codigoEmail.validadeMinutos", "Validade do código de 2FA enviado por e-mail, em minutos.", new[] { "Sistema", "Empresa" }, 15m, 5m, "BACKOFFICE.AUTH", true, "int", "10", null },
                    { new Guid("0193a000-0000-7000-8000-000000000007"), "auth.bloqueio.tentativas", "Erros seguidos de senha até o bloqueio temporário.", new[] { "Sistema", "Empresa" }, 10m, 3m, "BACKOFFICE.AUTH", true, "int", "5", null },
                    { new Guid("0193a000-0000-7000-8000-000000000008"), "auth.bloqueio.minutos", "Duração do bloqueio temporário, em minutos.", new[] { "Sistema", "Empresa" }, 60m, 5m, "BACKOFFICE.AUTH", true, "int", "15", null },
                    { new Guid("0193a000-0000-7000-8000-000000000009"), "auth.senhaProvisoria.validadeHoras", "Validade da senha provisória, em horas.", new[] { "Sistema", "Empresa" }, 168m, 1m, "BACKOFFICE.AUTH", true, "int", "72", null },
                    { new Guid("0193a000-0000-7000-8000-000000000010"), "auth.convite.validadeHoras", "Validade do link de convite, em horas.", new[] { "Sistema", "Empresa" }, 168m, 1m, "BACKOFFICE.AUTH", true, "int", "72", null },
                    { new Guid("0193a000-0000-7000-8000-000000000011"), "auth.senha.tamanhoMinimo", "Tamanho mínimo da senha.", new[] { "Sistema", "Empresa" }, 64m, 8m, "BACKOFFICE.AUTH", true, "int", "8", null },
                    { new Guid("0193a000-0000-7000-8000-000000000012"), "auth.suporte.duracaoMinutos", "Duração da sessão de suporte do staff, em minutos.", new[] { "Sistema", "Empresa" }, 240m, 15m, "BACKOFFICE.AUTH", true, "int", "60", null }
                });

            migrationBuilder.CreateIndex(
                name: "IX_ParametroDefinicao_Chave",
                schema: "gestao",
                table: "ParametroDefinicao",
                column: "Chave",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ParametroValor_DefinicaoId_Escopo_EscopoId",
                schema: "gestao",
                table: "ParametroValor",
                columns: new[] { "DefinicaoId", "Escopo", "EscopoId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ParametroValor",
                schema: "gestao");

            migrationBuilder.DropTable(
                name: "ParametroDefinicao",
                schema: "gestao");
        }
    }
}

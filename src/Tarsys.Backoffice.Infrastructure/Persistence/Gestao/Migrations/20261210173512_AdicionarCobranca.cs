using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Tarsys.Backoffice.Infrastructure.Persistence.Gestao.Migrations
{
    /// <summary>
    /// Spec 008 (research R16): preço do plano, catálogo de extras, ciclo e isenção da licença, faturas, cobranças e
    /// pagamentos, e o seed <c>cobranca.*</c>. Só aditiva; nenhuma licença ganha ciclo aqui (R17).
    /// </summary>
    public partial class AdicionarCobranca : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "PrecoMensal",
                schema: "gestao",
                table: "Plano",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DiaVencimento",
                schema: "gestao",
                table: "Licenca",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "Isenta",
                schema: "gestao",
                table: "Licenca",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateOnly>(
                name: "IsentaAte",
                schema: "gestao",
                table: "Licenca",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoIsencao",
                schema: "gestao",
                table: "Licenca",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoSuspensao",
                schema: "gestao",
                table: "Licenca",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "ProximoVencimento",
                schema: "gestao",
                table: "Licenca",
                type: "date",
                nullable: true);

            // Spec 008 (research R9): as licenças já suspensas foram suspensas pelo staff e não voltam sozinhas com pagamento.
            migrationBuilder.Sql("""update gestao."Licenca" set "MotivoSuspensao" = 'Staff' where "Status" = 'Suspensa';""");

            migrationBuilder.CreateTable(
                name: "Fatura",
                schema: "gestao",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uuid", nullable: false),
                    LicencaId = table.Column<Guid>(type: "uuid", nullable: false),
                    Produto = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    CicloInicio = table.Column<DateOnly>(type: "date", nullable: false),
                    CicloFim = table.Column<DateOnly>(type: "date", nullable: false),
                    Vencimento = table.Column<DateOnly>(type: "date", nullable: false),
                    VencimentoOriginal = table.Column<DateOnly>(type: "date", nullable: false),
                    Situacao = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Total = table.Column<long>(type: "bigint", nullable: false),
                    Conferir = table.Column<bool>(type: "boolean", nullable: false),
                    MotivoConferencia = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    LembretesEnviados = table.Column<int>(type: "integer", nullable: false),
                    CriadaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    PagaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CanceladaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    MotivoCancelamento = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    MotivoProrrogacao = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Fatura", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Fatura_Empresa_EmpresaId",
                        column: x => x.EmpresaId,
                        principalSchema: "gestao",
                        principalTable: "Empresa",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Fatura_Licenca_LicencaId",
                        column: x => x.LicencaId,
                        principalSchema: "gestao",
                        principalTable: "Licenca",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PrecoExtra",
                schema: "gestao",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Produto = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Tipo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Item = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    PrecoUnitario = table.Column<long>(type: "bigint", nullable: false),
                    AlteradoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PrecoExtra", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PrecoExtra_ProdutoTarsys_Produto",
                        column: x => x.Produto,
                        principalSchema: "gestao",
                        principalTable: "ProdutoTarsys",
                        principalColumn: "Codigo",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CobrancaGateway",
                schema: "gestao",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FaturaId = table.Column<Guid>(type: "uuid", nullable: false),
                    Provedor = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    IdExterno = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    CodigoPix = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    QrBase64 = table.Column<string>(type: "text", nullable: true),
                    Valor = table.Column<long>(type: "bigint", nullable: false),
                    ExpiraEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Situacao = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    CriadaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CobrancaGateway", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CobrancaGateway_Fatura_FaturaId",
                        column: x => x.FaturaId,
                        principalSchema: "gestao",
                        principalTable: "Fatura",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ItemFatura",
                schema: "gestao",
                columns: table => new
                {
                    FaturaId = table.Column<Guid>(type: "uuid", nullable: false),
                    Ordem = table.Column<int>(type: "integer", nullable: false),
                    Tipo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Descricao = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Quantidade = table.Column<int>(type: "integer", nullable: false),
                    PrecoUnitario = table.Column<long>(type: "bigint", nullable: false),
                    Total = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ItemFatura", x => new { x.FaturaId, x.Ordem });
                    table.ForeignKey(
                        name: "FK_ItemFatura_Fatura_FaturaId",
                        column: x => x.FaturaId,
                        principalSchema: "gestao",
                        principalTable: "Fatura",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PagamentoFatura",
                schema: "gestao",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FaturaId = table.Column<Guid>(type: "uuid", nullable: false),
                    Forma = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Provedor = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    IdExterno = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Valor = table.Column<long>(type: "bigint", nullable: false),
                    PagoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Observacao = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    RegistradoPor = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PagamentoFatura", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PagamentoFatura_Fatura_FaturaId",
                        column: x => x.FaturaId,
                        principalSchema: "gestao",
                        principalTable: "Fatura",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                schema: "gestao",
                table: "ParametroDefinicao",
                columns: new[] { "Id", "Chave", "Descricao", "EscoposPermitidos", "Maximo", "Minimo", "Modulo", "SomenteStaff", "Tipo", "ValorPadrao", "ValoresPermitidos" },
                values: new object[,]
                {
                    { new Guid("0193a000-0000-7000-8001-000000000001"), "cobranca.antecedenciaDias", "Quantos dias antes do vencimento a fatura é gerada.", new[] { "Sistema", "Empresa" }, 28m, 1m, "BACKOFFICE.COBRANCA", true, "int", "5", null },
                    { new Guid("0193a000-0000-7000-8001-000000000002"), "cobranca.toleranciaDias", "Dias depois do vencimento até a licença ser suspensa por falta de pagamento.", new[] { "Sistema", "Empresa" }, 60m, 0m, "BACKOFFICE.COBRANCA", true, "int", "7", null },
                    { new Guid("0193a000-0000-7000-8001-000000000003"), "cobranca.lembreteDias", "Dias depois do vencimento em que vai o segundo lembrete.", new[] { "Sistema", "Empresa" }, 30m, 1m, "BACKOFFICE.COBRANCA", true, "int", "3", null },
                    { new Guid("0193a000-0000-7000-8001-000000000004"), "cobranca.diasPrimeiroVencimento", "Prazo da primeira fatura, em dias, contado da ativação paga.", new[] { "Sistema", "Empresa" }, 30m, 0m, "BACKOFFICE.COBRANCA", true, "int", "3", null }
                });

            migrationBuilder.CreateIndex(
                name: "IX_CobrancaGateway_FaturaId",
                schema: "gestao",
                table: "CobrancaGateway",
                column: "FaturaId");

            migrationBuilder.CreateIndex(
                name: "IX_CobrancaGateway_Provedor_IdExterno",
                schema: "gestao",
                table: "CobrancaGateway",
                columns: new[] { "Provedor", "IdExterno" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CobrancaGateway_Situacao",
                schema: "gestao",
                table: "CobrancaGateway",
                column: "Situacao",
                filter: "\"Situacao\" = 'Pendente'");

            migrationBuilder.CreateIndex(
                name: "IX_Fatura_EmpresaId_Vencimento",
                schema: "gestao",
                table: "Fatura",
                columns: new[] { "EmpresaId", "Vencimento" });

            migrationBuilder.CreateIndex(
                name: "IX_Fatura_LicencaId_CicloInicio",
                schema: "gestao",
                table: "Fatura",
                columns: new[] { "LicencaId", "CicloInicio" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Fatura_Situacao_Vencimento",
                schema: "gestao",
                table: "Fatura",
                columns: new[] { "Situacao", "Vencimento" });

            migrationBuilder.CreateIndex(
                name: "IX_PagamentoFatura_FaturaId",
                schema: "gestao",
                table: "PagamentoFatura",
                column: "FaturaId");

            migrationBuilder.CreateIndex(
                name: "IX_PagamentoFatura_Provedor_IdExterno",
                schema: "gestao",
                table: "PagamentoFatura",
                columns: new[] { "Provedor", "IdExterno" },
                unique: true,
                filter: "\"IdExterno\" is not null");

            migrationBuilder.CreateIndex(
                name: "IX_PrecoExtra_Produto_Tipo_Item",
                schema: "gestao",
                table: "PrecoExtra",
                columns: new[] { "Produto", "Tipo", "Item" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CobrancaGateway",
                schema: "gestao");

            migrationBuilder.DropTable(
                name: "ItemFatura",
                schema: "gestao");

            migrationBuilder.DropTable(
                name: "PagamentoFatura",
                schema: "gestao");

            migrationBuilder.DropTable(
                name: "PrecoExtra",
                schema: "gestao");

            migrationBuilder.DropTable(
                name: "Fatura",
                schema: "gestao");

            migrationBuilder.DeleteData(
                schema: "gestao",
                table: "ParametroDefinicao",
                keyColumn: "Id",
                keyValue: new Guid("0193a000-0000-7000-8001-000000000001"));

            migrationBuilder.DeleteData(
                schema: "gestao",
                table: "ParametroDefinicao",
                keyColumn: "Id",
                keyValue: new Guid("0193a000-0000-7000-8001-000000000002"));

            migrationBuilder.DeleteData(
                schema: "gestao",
                table: "ParametroDefinicao",
                keyColumn: "Id",
                keyValue: new Guid("0193a000-0000-7000-8001-000000000003"));

            migrationBuilder.DeleteData(
                schema: "gestao",
                table: "ParametroDefinicao",
                keyColumn: "Id",
                keyValue: new Guid("0193a000-0000-7000-8001-000000000004"));

            migrationBuilder.DropColumn(
                name: "PrecoMensal",
                schema: "gestao",
                table: "Plano");

            migrationBuilder.DropColumn(
                name: "DiaVencimento",
                schema: "gestao",
                table: "Licenca");

            migrationBuilder.DropColumn(
                name: "Isenta",
                schema: "gestao",
                table: "Licenca");

            migrationBuilder.DropColumn(
                name: "IsentaAte",
                schema: "gestao",
                table: "Licenca");

            migrationBuilder.DropColumn(
                name: "MotivoIsencao",
                schema: "gestao",
                table: "Licenca");

            migrationBuilder.DropColumn(
                name: "MotivoSuspensao",
                schema: "gestao",
                table: "Licenca");

            migrationBuilder.DropColumn(
                name: "ProximoVencimento",
                schema: "gestao",
                table: "Licenca");
        }
    }
}

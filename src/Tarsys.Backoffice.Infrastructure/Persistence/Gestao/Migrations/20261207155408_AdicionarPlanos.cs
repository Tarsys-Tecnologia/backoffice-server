using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tarsys.Backoffice.Infrastructure.Persistence.Gestao.Migrations
{
    /// <inheritdoc />
    public partial class AdicionarPlanos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "LimitesSobrescritos",
                schema: "gestao",
                table: "Licenca",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'{}'::jsonb");

            migrationBuilder.AddColumn<Guid>(
                name: "PlanoId",
                schema: "gestao",
                table: "Licenca",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ModuloEmpresa",
                schema: "gestao",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uuid", nullable: false),
                    Modulo = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Ligado = table.Column<bool>(type: "boolean", nullable: false),
                    AlteradoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ModuloEmpresa", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ModuloEmpresa_Empresa_EmpresaId",
                        column: x => x.EmpresaId,
                        principalSchema: "gestao",
                        principalTable: "Empresa",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ModuloEmpresa_Modulo_Modulo",
                        column: x => x.Modulo,
                        principalSchema: "gestao",
                        principalTable: "Modulo",
                        principalColumn: "Codigo",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Plano",
                schema: "gestao",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Produto = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Codigo = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Nome = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Descricao = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Situacao = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Limites = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'{}'::jsonb"),
                    CriadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    AlteradoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Plano", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Plano_ProdutoTarsys_Produto",
                        column: x => x.Produto,
                        principalSchema: "gestao",
                        principalTable: "ProdutoTarsys",
                        principalColumn: "Codigo",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PlanoModulo",
                schema: "gestao",
                columns: table => new
                {
                    PlanoId = table.Column<Guid>(type: "uuid", nullable: false),
                    Modulo = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlanoModulo", x => new { x.PlanoId, x.Modulo });
                    table.ForeignKey(
                        name: "FK_PlanoModulo_Modulo_Modulo",
                        column: x => x.Modulo,
                        principalSchema: "gestao",
                        principalTable: "Modulo",
                        principalColumn: "Codigo",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PlanoModulo_Plano_PlanoId",
                        column: x => x.PlanoId,
                        principalSchema: "gestao",
                        principalTable: "Plano",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Licenca_PlanoId",
                schema: "gestao",
                table: "Licenca",
                column: "PlanoId");

            migrationBuilder.CreateIndex(
                name: "IX_ModuloEmpresa_EmpresaId_Modulo",
                schema: "gestao",
                table: "ModuloEmpresa",
                columns: new[] { "EmpresaId", "Modulo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ModuloEmpresa_Modulo",
                schema: "gestao",
                table: "ModuloEmpresa",
                column: "Modulo");

            migrationBuilder.CreateIndex(
                name: "IX_Plano_Produto_Codigo",
                schema: "gestao",
                table: "Plano",
                columns: new[] { "Produto", "Codigo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Plano_Produto_Situacao",
                schema: "gestao",
                table: "Plano",
                columns: new[] { "Produto", "Situacao" });

            migrationBuilder.CreateIndex(
                name: "IX_PlanoModulo_Modulo",
                schema: "gestao",
                table: "PlanoModulo",
                column: "Modulo");

            migrationBuilder.AddForeignKey(
                name: "FK_Licenca_Plano_PlanoId",
                schema: "gestao",
                table: "Licenca",
                column: "PlanoId",
                principalSchema: "gestao",
                principalTable: "Plano",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            // Dados (spec 007, R4, Q1): cada (produto, código derivado) das licenças em texto livre vira um plano Ativo com
            // todos os módulos do produto e sem limites; a licença liga ao plano e passa a guardar o código. Código derivado:
            // trim, sem acento, maiúsculas, fora de [A-Z0-9] vira _, sem _ nas pontas, até 50; vazio vira LEGADO; começando
            // por dígito (ou com uma letra só) ganha P_. Não grava evento na outbox (R4).
            migrationBuilder.Sql("""
                create temporary table plano_legado as
                with base as (
                    select l."Id" as licenca_id, l."Produto" as produto, btrim(l."Plano") as original,
                           regexp_replace(regexp_replace(upper(translate(btrim(l."Plano"),
                               'áàâãäåéèêëíìîïóòôõöúùûüçñÁÀÂÃÄÅÉÈÊËÍÌÎÏÓÒÔÕÖÚÙÛÜÇÑ',
                               'aaaaaaeeeeiiiiooooouuuucnAAAAAAEEEEIIIIOOOOOUUUUCN')), '[^A-Z0-9]+', '_', 'g'), '^_+|_+$', '', 'g') as limpo
                    from gestao."Licenca" l
                )
                select licenca_id, produto, original,
                       rtrim(left(case
                           when limpo = '' then 'LEGADO'
                           when limpo ~ '^[0-9]' or length(limpo) = 1 then 'P_' || limpo
                           else limpo end, 50), '_') as codigo
                from base;

                insert into gestao."Plano" ("Id", "Produto", "Codigo", "Nome", "Descricao", "Situacao", "Limites", "CriadoEm", "AlteradoEm")
                select gen_random_uuid(), produto, codigo, left(coalesce(nullif(min(original collate "C"), ''), codigo), 100), null,
                       'Ativo', '{}'::jsonb, now(), now()
                from plano_legado
                group by produto, codigo;

                insert into gestao."PlanoModulo" ("PlanoId", "Modulo")
                select p."Id", m."Codigo"
                from gestao."Plano" p
                join gestao."Modulo" m on m."Produto" = p."Produto";

                update gestao."Licenca" l
                set "PlanoId" = p."Id", "Plano" = p."Codigo"
                from plano_legado g
                join gestao."Plano" p on p."Produto" = g.produto and p."Codigo" = g.codigo
                where l."Id" = g.licenca_id;

                drop table plano_legado;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Licenca_Plano_PlanoId",
                schema: "gestao",
                table: "Licenca");

            migrationBuilder.DropTable(
                name: "ModuloEmpresa",
                schema: "gestao");

            migrationBuilder.DropTable(
                name: "PlanoModulo",
                schema: "gestao");

            migrationBuilder.DropTable(
                name: "Plano",
                schema: "gestao");

            migrationBuilder.DropIndex(
                name: "IX_Licenca_PlanoId",
                schema: "gestao",
                table: "Licenca");

            migrationBuilder.DropColumn(
                name: "LimitesSobrescritos",
                schema: "gestao",
                table: "Licenca");

            migrationBuilder.DropColumn(
                name: "PlanoId",
                schema: "gestao",
                table: "Licenca");
        }
    }
}

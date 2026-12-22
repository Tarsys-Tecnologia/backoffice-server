using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tarsys.Backoffice.Infrastructure.Persistence.Gestao.Migrations
{
    /// <inheritdoc />
    public partial class PermitirModulosDeProdutosNovos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Modulo_Codigo",
                schema: "gestao",
                table: "Modulo");

            migrationBuilder.AlterColumn<string>(
                name: "Modulo",
                schema: "gestao",
                table: "PlanoModulo",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(40)",
                oldMaxLength: 40);

            migrationBuilder.AlterColumn<string>(
                name: "Modulo",
                schema: "gestao",
                table: "ModuloEmpresa",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(40)",
                oldMaxLength: 40);

            migrationBuilder.AlterColumn<string>(
                name: "Codigo",
                schema: "gestao",
                table: "Modulo",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(40)",
                oldMaxLength: 40);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Irreversível depois de cadastrar produto/módulo novo (falha no CHECK/colunas); para voltar o código, não rode o Down.
            migrationBuilder.AlterColumn<string>(
                name: "Modulo",
                schema: "gestao",
                table: "PlanoModulo",
                type: "character varying(40)",
                maxLength: 40,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(50)",
                oldMaxLength: 50);

            migrationBuilder.AlterColumn<string>(
                name: "Modulo",
                schema: "gestao",
                table: "ModuloEmpresa",
                type: "character varying(40)",
                maxLength: 40,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(50)",
                oldMaxLength: 50);

            migrationBuilder.AlterColumn<string>(
                name: "Codigo",
                schema: "gestao",
                table: "Modulo",
                type: "character varying(40)",
                maxLength: 40,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(50)",
                oldMaxLength: 50);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Modulo_Codigo",
                schema: "gestao",
                table: "Modulo",
                sql: "\"Codigo\" ~ '^(CRM|BOT)[.][A-Z_]+$'");
        }
    }
}

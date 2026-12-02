using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tarsys.Backoffice.Infrastructure.Persistence.Identidade.Migrations
{
    /// <inheritdoc />
    public partial class AdicionarIdentidade : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "identidade");

            migrationBuilder.CreateTable(
                name: "OidcAplicacao",
                schema: "identidade",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ApplicationType = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    ClientId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    ClientSecret = table.Column<string>(type: "text", nullable: true),
                    ClientType = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    ConcurrencyToken = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    ConsentType = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    DisplayName = table.Column<string>(type: "text", nullable: true),
                    DisplayNames = table.Column<string>(type: "text", nullable: true),
                    JsonWebKeySet = table.Column<string>(type: "text", nullable: true),
                    Permissions = table.Column<string>(type: "text", nullable: true),
                    PostLogoutRedirectUris = table.Column<string>(type: "text", nullable: true),
                    Properties = table.Column<string>(type: "text", nullable: true),
                    RedirectUris = table.Column<string>(type: "text", nullable: true),
                    Requirements = table.Column<string>(type: "text", nullable: true),
                    Settings = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OidcAplicacao", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "OidcEscopo",
                schema: "identidade",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ConcurrencyToken = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    Description = table.Column<string>(type: "text", nullable: true),
                    Descriptions = table.Column<string>(type: "text", nullable: true),
                    DisplayName = table.Column<string>(type: "text", nullable: true),
                    DisplayNames = table.Column<string>(type: "text", nullable: true),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Properties = table.Column<string>(type: "text", nullable: true),
                    Resources = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OidcEscopo", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Pessoa",
                schema: "identidade",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Nome = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: true),
                    EmailConfirmado = table.Column<bool>(type: "boolean", nullable: false),
                    HashSenha = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    SenhaProvisoriaAte = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DoisFatoresLigado = table.Column<bool>(type: "boolean", nullable: false),
                    ErrosSeguidos = table.Column<int>(type: "integer", nullable: false),
                    BloqueadaAte = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CriadaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Pessoa", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "RegistroAutenticacao",
                schema: "identidade",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OcorreuEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Evento = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Motivo = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    EmpresaId = table.Column<Guid>(type: "uuid", nullable: true),
                    AcessoId = table.Column<Guid>(type: "uuid", nullable: true),
                    Ip = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: true),
                    Navegador = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    CorrelationId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RegistroAutenticacao", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "OidcAutorizacao",
                schema: "identidade",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ApplicationId = table.Column<Guid>(type: "uuid", nullable: true),
                    ConcurrencyToken = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Properties = table.Column<string>(type: "text", nullable: true),
                    Scopes = table.Column<string>(type: "text", nullable: true),
                    Status = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    Subject = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    Type = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OidcAutorizacao", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OidcAutorizacao_OidcAplicacao_ApplicationId",
                        column: x => x.ApplicationId,
                        principalSchema: "identidade",
                        principalTable: "OidcAplicacao",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "Acesso",
                schema: "identidade",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PessoaId = table.Column<Guid>(type: "uuid", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uuid", nullable: false),
                    Usuario = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Situacao = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Cargo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    CriadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    AlteradoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Acesso", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Acesso_Pessoa_PessoaId",
                        column: x => x.PessoaId,
                        principalSchema: "identidade",
                        principalTable: "Pessoa",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "OidcToken",
                schema: "identidade",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ApplicationId = table.Column<Guid>(type: "uuid", nullable: true),
                    AuthorizationId = table.Column<Guid>(type: "uuid", nullable: true),
                    ConcurrencyToken = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ExpirationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Payload = table.Column<string>(type: "text", nullable: true),
                    Properties = table.Column<string>(type: "text", nullable: true),
                    RedemptionDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ReferenceId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Status = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    Subject = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    Type = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OidcToken", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OidcToken_OidcAplicacao_ApplicationId",
                        column: x => x.ApplicationId,
                        principalSchema: "identidade",
                        principalTable: "OidcAplicacao",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_OidcToken_OidcAutorizacao_AuthorizationId",
                        column: x => x.AuthorizationId,
                        principalSchema: "identidade",
                        principalTable: "OidcAutorizacao",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "AcessoProduto",
                schema: "identidade",
                columns: table => new
                {
                    AcessoId = table.Column<Guid>(type: "uuid", nullable: false),
                    Produto = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AcessoProduto", x => new { x.AcessoId, x.Produto });
                    table.ForeignKey(
                        name: "FK_AcessoProduto_Acesso_AcessoId",
                        column: x => x.AcessoId,
                        principalSchema: "identidade",
                        principalTable: "Acesso",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AcessoUnidade",
                schema: "identidade",
                columns: table => new
                {
                    AcessoId = table.Column<Guid>(type: "uuid", nullable: false),
                    UnidadeId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AcessoUnidade", x => new { x.AcessoId, x.UnidadeId });
                    table.ForeignKey(
                        name: "FK_AcessoUnidade_Acesso_AcessoId",
                        column: x => x.AcessoId,
                        principalSchema: "identidade",
                        principalTable: "Acesso",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SessaoLogin",
                schema: "identidade",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AcessoId = table.Column<Guid>(type: "uuid", nullable: false),
                    EtapaPendente = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    Amr = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    IniciadaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UltimaAtividadeEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    EncerradaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Ip = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: true),
                    Navegador = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SessaoLogin", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SessaoLogin_Acesso_AcessoId",
                        column: x => x.AcessoId,
                        principalSchema: "identidade",
                        principalTable: "Acesso",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TokenUsoUnico",
                schema: "identidade",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AcessoId = table.Column<Guid>(type: "uuid", nullable: false),
                    Finalidade = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    HashToken = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ExpiraEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UsadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    InvalidadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TokenUsoUnico", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TokenUsoUnico_Acesso_AcessoId",
                        column: x => x.AcessoId,
                        principalSchema: "identidade",
                        principalTable: "Acesso",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CodigoVerificacao",
                schema: "identidade",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SessaoLoginId = table.Column<Guid>(type: "uuid", nullable: false),
                    HashCodigo = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ExpiraEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Tentativas = table.Column<int>(type: "integer", nullable: false),
                    EnviadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UsadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CodigoVerificacao", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CodigoVerificacao_SessaoLogin_SessaoLoginId",
                        column: x => x.SessaoLoginId,
                        principalSchema: "identidade",
                        principalTable: "SessaoLogin",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Acesso_EmpresaId_Usuario",
                schema: "identidade",
                table: "Acesso",
                columns: new[] { "EmpresaId", "Usuario" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Acesso_PessoaId",
                schema: "identidade",
                table: "Acesso",
                column: "PessoaId");

            migrationBuilder.CreateIndex(
                name: "IX_CodigoVerificacao_SessaoLoginId",
                schema: "identidade",
                table: "CodigoVerificacao",
                column: "SessaoLoginId");

            migrationBuilder.CreateIndex(
                name: "IX_OidcAplicacao_ClientId",
                schema: "identidade",
                table: "OidcAplicacao",
                column: "ClientId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OidcAutorizacao_ApplicationId_Status_Subject_Type",
                schema: "identidade",
                table: "OidcAutorizacao",
                columns: new[] { "ApplicationId", "Status", "Subject", "Type" });

            migrationBuilder.CreateIndex(
                name: "IX_OidcEscopo_Name",
                schema: "identidade",
                table: "OidcEscopo",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OidcToken_ApplicationId_Status_Subject_Type",
                schema: "identidade",
                table: "OidcToken",
                columns: new[] { "ApplicationId", "Status", "Subject", "Type" });

            migrationBuilder.CreateIndex(
                name: "IX_OidcToken_AuthorizationId",
                schema: "identidade",
                table: "OidcToken",
                column: "AuthorizationId");

            migrationBuilder.CreateIndex(
                name: "IX_OidcToken_ReferenceId",
                schema: "identidade",
                table: "OidcToken",
                column: "ReferenceId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RegistroAutenticacao_AcessoId",
                schema: "identidade",
                table: "RegistroAutenticacao",
                column: "AcessoId");

            migrationBuilder.CreateIndex(
                name: "IX_RegistroAutenticacao_OcorreuEm",
                schema: "identidade",
                table: "RegistroAutenticacao",
                column: "OcorreuEm");

            migrationBuilder.CreateIndex(
                name: "IX_SessaoLogin_AcessoId",
                schema: "identidade",
                table: "SessaoLogin",
                column: "AcessoId");

            migrationBuilder.CreateIndex(
                name: "IX_TokenUsoUnico_AcessoId_Finalidade",
                schema: "identidade",
                table: "TokenUsoUnico",
                columns: new[] { "AcessoId", "Finalidade" });

            migrationBuilder.CreateIndex(
                name: "IX_TokenUsoUnico_HashToken",
                schema: "identidade",
                table: "TokenUsoUnico",
                column: "HashToken",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AcessoProduto",
                schema: "identidade");

            migrationBuilder.DropTable(
                name: "AcessoUnidade",
                schema: "identidade");

            migrationBuilder.DropTable(
                name: "CodigoVerificacao",
                schema: "identidade");

            migrationBuilder.DropTable(
                name: "OidcEscopo",
                schema: "identidade");

            migrationBuilder.DropTable(
                name: "OidcToken",
                schema: "identidade");

            migrationBuilder.DropTable(
                name: "RegistroAutenticacao",
                schema: "identidade");

            migrationBuilder.DropTable(
                name: "TokenUsoUnico",
                schema: "identidade");

            migrationBuilder.DropTable(
                name: "SessaoLogin",
                schema: "identidade");

            migrationBuilder.DropTable(
                name: "OidcAutorizacao",
                schema: "identidade");

            migrationBuilder.DropTable(
                name: "Acesso",
                schema: "identidade");

            migrationBuilder.DropTable(
                name: "OidcAplicacao",
                schema: "identidade");

            migrationBuilder.DropTable(
                name: "Pessoa",
                schema: "identidade");
        }
    }
}

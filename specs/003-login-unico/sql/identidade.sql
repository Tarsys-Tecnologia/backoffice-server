START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM identidade."__EFMigrationsHistory" WHERE "MigrationId" = '20261202105022_AdicionarIdentidade') THEN
        IF NOT EXISTS(SELECT 1 FROM pg_namespace WHERE nspname = 'identidade') THEN
            CREATE SCHEMA identidade;
        END IF;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM identidade."__EFMigrationsHistory" WHERE "MigrationId" = '20261202105022_AdicionarIdentidade') THEN
    CREATE TABLE identidade."OidcAplicacao" (
        "Id" uuid NOT NULL,
        "ApplicationType" character varying(50),
        "ClientId" character varying(100),
        "ClientSecret" text,
        "ClientType" character varying(50),
        "ConcurrencyToken" character varying(50),
        "ConsentType" character varying(50),
        "DisplayName" text,
        "DisplayNames" text,
        "JsonWebKeySet" text,
        "Permissions" text,
        "PostLogoutRedirectUris" text,
        "Properties" text,
        "RedirectUris" text,
        "Requirements" text,
        "Settings" text,
        CONSTRAINT "PK_OidcAplicacao" PRIMARY KEY ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM identidade."__EFMigrationsHistory" WHERE "MigrationId" = '20261202105022_AdicionarIdentidade') THEN
    CREATE TABLE identidade."OidcEscopo" (
        "Id" uuid NOT NULL,
        "ConcurrencyToken" character varying(50),
        "Description" text,
        "Descriptions" text,
        "DisplayName" text,
        "DisplayNames" text,
        "Name" character varying(200),
        "Properties" text,
        "Resources" text,
        CONSTRAINT "PK_OidcEscopo" PRIMARY KEY ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM identidade."__EFMigrationsHistory" WHERE "MigrationId" = '20261202105022_AdicionarIdentidade') THEN
    CREATE TABLE identidade."Pessoa" (
        "Id" uuid NOT NULL,
        "Nome" character varying(120) NOT NULL,
        "Email" character varying(254),
        "EmailConfirmado" boolean NOT NULL,
        "HashSenha" character varying(200),
        "SenhaProvisoriaAte" timestamp with time zone,
        "DoisFatoresLigado" boolean NOT NULL,
        "ErrosSeguidos" integer NOT NULL,
        "BloqueadaAte" timestamp with time zone,
        "CriadaEm" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_Pessoa" PRIMARY KEY ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM identidade."__EFMigrationsHistory" WHERE "MigrationId" = '20261202105022_AdicionarIdentidade') THEN
    CREATE TABLE identidade."RegistroAutenticacao" (
        "Id" uuid NOT NULL,
        "OcorreuEm" timestamp with time zone NOT NULL,
        "Evento" character varying(40) NOT NULL,
        "Motivo" character varying(40),
        "EmpresaId" uuid,
        "AcessoId" uuid,
        "Ip" character varying(45),
        "Navegador" character varying(300),
        "CorrelationId" character varying(64),
        CONSTRAINT "PK_RegistroAutenticacao" PRIMARY KEY ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM identidade."__EFMigrationsHistory" WHERE "MigrationId" = '20261202105022_AdicionarIdentidade') THEN
    CREATE TABLE identidade."OidcAutorizacao" (
        "Id" uuid NOT NULL,
        "ApplicationId" uuid,
        "ConcurrencyToken" character varying(50),
        "CreationDate" timestamp with time zone,
        "Properties" text,
        "Scopes" text,
        "Status" character varying(50),
        "Subject" character varying(400),
        "Type" character varying(50),
        CONSTRAINT "PK_OidcAutorizacao" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_OidcAutorizacao_OidcAplicacao_ApplicationId" FOREIGN KEY ("ApplicationId") REFERENCES identidade."OidcAplicacao" ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM identidade."__EFMigrationsHistory" WHERE "MigrationId" = '20261202105022_AdicionarIdentidade') THEN
    CREATE TABLE identidade."Acesso" (
        "Id" uuid NOT NULL,
        "PessoaId" uuid NOT NULL,
        "EmpresaId" uuid NOT NULL,
        "Usuario" character varying(30) NOT NULL,
        "Situacao" character varying(20) NOT NULL,
        "Cargo" character varying(20) NOT NULL,
        "CriadoEm" timestamp with time zone NOT NULL,
        "AlteradoEm" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_Acesso" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_Acesso_Pessoa_PessoaId" FOREIGN KEY ("PessoaId") REFERENCES identidade."Pessoa" ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM identidade."__EFMigrationsHistory" WHERE "MigrationId" = '20261202105022_AdicionarIdentidade') THEN
    CREATE TABLE identidade."OidcToken" (
        "Id" uuid NOT NULL,
        "ApplicationId" uuid,
        "AuthorizationId" uuid,
        "ConcurrencyToken" character varying(50),
        "CreationDate" timestamp with time zone,
        "ExpirationDate" timestamp with time zone,
        "Payload" text,
        "Properties" text,
        "RedemptionDate" timestamp with time zone,
        "ReferenceId" character varying(100),
        "Status" character varying(50),
        "Subject" character varying(400),
        "Type" character varying(150),
        CONSTRAINT "PK_OidcToken" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_OidcToken_OidcAplicacao_ApplicationId" FOREIGN KEY ("ApplicationId") REFERENCES identidade."OidcAplicacao" ("Id"),
        CONSTRAINT "FK_OidcToken_OidcAutorizacao_AuthorizationId" FOREIGN KEY ("AuthorizationId") REFERENCES identidade."OidcAutorizacao" ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM identidade."__EFMigrationsHistory" WHERE "MigrationId" = '20261202105022_AdicionarIdentidade') THEN
    CREATE TABLE identidade."AcessoProduto" (
        "AcessoId" uuid NOT NULL,
        "Produto" character varying(20) NOT NULL,
        CONSTRAINT "PK_AcessoProduto" PRIMARY KEY ("AcessoId", "Produto"),
        CONSTRAINT "FK_AcessoProduto_Acesso_AcessoId" FOREIGN KEY ("AcessoId") REFERENCES identidade."Acesso" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM identidade."__EFMigrationsHistory" WHERE "MigrationId" = '20261202105022_AdicionarIdentidade') THEN
    CREATE TABLE identidade."AcessoUnidade" (
        "AcessoId" uuid NOT NULL,
        "UnidadeId" uuid NOT NULL,
        CONSTRAINT "PK_AcessoUnidade" PRIMARY KEY ("AcessoId", "UnidadeId"),
        CONSTRAINT "FK_AcessoUnidade_Acesso_AcessoId" FOREIGN KEY ("AcessoId") REFERENCES identidade."Acesso" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM identidade."__EFMigrationsHistory" WHERE "MigrationId" = '20261202105022_AdicionarIdentidade') THEN
    CREATE TABLE identidade."SessaoLogin" (
        "Id" uuid NOT NULL,
        "AcessoId" uuid NOT NULL,
        "EtapaPendente" character varying(20),
        "Amr" character varying(20) NOT NULL,
        "IniciadaEm" timestamp with time zone NOT NULL,
        "UltimaAtividadeEm" timestamp with time zone NOT NULL,
        "EncerradaEm" timestamp with time zone,
        "Ip" character varying(45),
        "Navegador" character varying(300),
        CONSTRAINT "PK_SessaoLogin" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_SessaoLogin_Acesso_AcessoId" FOREIGN KEY ("AcessoId") REFERENCES identidade."Acesso" ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM identidade."__EFMigrationsHistory" WHERE "MigrationId" = '20261202105022_AdicionarIdentidade') THEN
    CREATE TABLE identidade."TokenUsoUnico" (
        "Id" uuid NOT NULL,
        "AcessoId" uuid NOT NULL,
        "Finalidade" character varying(20) NOT NULL,
        "HashToken" character varying(64) NOT NULL,
        "ExpiraEm" timestamp with time zone NOT NULL,
        "UsadoEm" timestamp with time zone,
        "InvalidadoEm" timestamp with time zone,
        CONSTRAINT "PK_TokenUsoUnico" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_TokenUsoUnico_Acesso_AcessoId" FOREIGN KEY ("AcessoId") REFERENCES identidade."Acesso" ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM identidade."__EFMigrationsHistory" WHERE "MigrationId" = '20261202105022_AdicionarIdentidade') THEN
    CREATE TABLE identidade."CodigoVerificacao" (
        "Id" uuid NOT NULL,
        "SessaoLoginId" uuid NOT NULL,
        "HashCodigo" character varying(64) NOT NULL,
        "ExpiraEm" timestamp with time zone NOT NULL,
        "Tentativas" integer NOT NULL,
        "EnviadoEm" timestamp with time zone NOT NULL,
        "UsadoEm" timestamp with time zone,
        CONSTRAINT "PK_CodigoVerificacao" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_CodigoVerificacao_SessaoLogin_SessaoLoginId" FOREIGN KEY ("SessaoLoginId") REFERENCES identidade."SessaoLogin" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM identidade."__EFMigrationsHistory" WHERE "MigrationId" = '20261202105022_AdicionarIdentidade') THEN
    CREATE UNIQUE INDEX "IX_Acesso_EmpresaId_Usuario" ON identidade."Acesso" ("EmpresaId", "Usuario");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM identidade."__EFMigrationsHistory" WHERE "MigrationId" = '20261202105022_AdicionarIdentidade') THEN
    CREATE INDEX "IX_Acesso_PessoaId" ON identidade."Acesso" ("PessoaId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM identidade."__EFMigrationsHistory" WHERE "MigrationId" = '20261202105022_AdicionarIdentidade') THEN
    CREATE INDEX "IX_CodigoVerificacao_SessaoLoginId" ON identidade."CodigoVerificacao" ("SessaoLoginId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM identidade."__EFMigrationsHistory" WHERE "MigrationId" = '20261202105022_AdicionarIdentidade') THEN
    CREATE UNIQUE INDEX "IX_OidcAplicacao_ClientId" ON identidade."OidcAplicacao" ("ClientId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM identidade."__EFMigrationsHistory" WHERE "MigrationId" = '20261202105022_AdicionarIdentidade') THEN
    CREATE INDEX "IX_OidcAutorizacao_ApplicationId_Status_Subject_Type" ON identidade."OidcAutorizacao" ("ApplicationId", "Status", "Subject", "Type");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM identidade."__EFMigrationsHistory" WHERE "MigrationId" = '20261202105022_AdicionarIdentidade') THEN
    CREATE UNIQUE INDEX "IX_OidcEscopo_Name" ON identidade."OidcEscopo" ("Name");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM identidade."__EFMigrationsHistory" WHERE "MigrationId" = '20261202105022_AdicionarIdentidade') THEN
    CREATE INDEX "IX_OidcToken_ApplicationId_Status_Subject_Type" ON identidade."OidcToken" ("ApplicationId", "Status", "Subject", "Type");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM identidade."__EFMigrationsHistory" WHERE "MigrationId" = '20261202105022_AdicionarIdentidade') THEN
    CREATE INDEX "IX_OidcToken_AuthorizationId" ON identidade."OidcToken" ("AuthorizationId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM identidade."__EFMigrationsHistory" WHERE "MigrationId" = '20261202105022_AdicionarIdentidade') THEN
    CREATE UNIQUE INDEX "IX_OidcToken_ReferenceId" ON identidade."OidcToken" ("ReferenceId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM identidade."__EFMigrationsHistory" WHERE "MigrationId" = '20261202105022_AdicionarIdentidade') THEN
    CREATE INDEX "IX_RegistroAutenticacao_AcessoId" ON identidade."RegistroAutenticacao" ("AcessoId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM identidade."__EFMigrationsHistory" WHERE "MigrationId" = '20261202105022_AdicionarIdentidade') THEN
    CREATE INDEX "IX_RegistroAutenticacao_OcorreuEm" ON identidade."RegistroAutenticacao" ("OcorreuEm");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM identidade."__EFMigrationsHistory" WHERE "MigrationId" = '20261202105022_AdicionarIdentidade') THEN
    CREATE INDEX "IX_SessaoLogin_AcessoId" ON identidade."SessaoLogin" ("AcessoId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM identidade."__EFMigrationsHistory" WHERE "MigrationId" = '20261202105022_AdicionarIdentidade') THEN
    CREATE INDEX "IX_TokenUsoUnico_AcessoId_Finalidade" ON identidade."TokenUsoUnico" ("AcessoId", "Finalidade");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM identidade."__EFMigrationsHistory" WHERE "MigrationId" = '20261202105022_AdicionarIdentidade') THEN
    CREATE UNIQUE INDEX "IX_TokenUsoUnico_HashToken" ON identidade."TokenUsoUnico" ("HashToken");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM identidade."__EFMigrationsHistory" WHERE "MigrationId" = '20261202105022_AdicionarIdentidade') THEN
    INSERT INTO identidade."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261202105022_AdicionarIdentidade', '10.0.15');
    END IF;
END $EF$;
COMMIT;


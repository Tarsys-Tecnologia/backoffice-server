DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM pg_namespace WHERE nspname = 'comum') THEN
        CREATE SCHEMA comum;
    END IF;
END $EF$;
CREATE TABLE IF NOT EXISTS comum."__EFMigrationsHistory" (
    "MigrationId" character varying(150) NOT NULL,
    "ProductVersion" character varying(32) NOT NULL,
    CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY ("MigrationId")
);

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM comum."__EFMigrationsHistory" WHERE "MigrationId" = '20261126222626_InicialComum') THEN
        IF NOT EXISTS(SELECT 1 FROM pg_namespace WHERE nspname = 'comum') THEN
            CREATE SCHEMA comum;
        END IF;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM comum."__EFMigrationsHistory" WHERE "MigrationId" = '20261126222626_InicialComum') THEN
    CREATE TABLE comum."Auditoria" (
        "Id" uuid NOT NULL,
        "OcorreuEm" timestamp with time zone NOT NULL,
        "EmpresaId" uuid,
        "UsuarioId" uuid,
        "UsuarioNome" character varying(150) NOT NULL,
        "Ator" jsonb,
        "Entidade" character varying(150) NOT NULL,
        "EntidadeId" character varying(100) NOT NULL,
        "Acao" character varying(20) NOT NULL,
        "Antes" jsonb,
        "Depois" jsonb,
        "CorrelationId" character varying(64) NOT NULL,
        CONSTRAINT "PK_Auditoria" PRIMARY KEY ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM comum."__EFMigrationsHistory" WHERE "MigrationId" = '20261126222626_InicialComum') THEN
    CREATE TABLE comum."OutboxMensagem" (
        "Id" uuid NOT NULL,
        "Tipo" character varying(20) NOT NULL,
        "Destino" character varying(50) NOT NULL,
        "EventType" character varying(100),
        "Versao" integer,
        "EmpresaId" uuid,
        "Conteudo" text NOT NULL,
        "CorrelationId" character varying(64) NOT NULL,
        "CriadoEm" timestamp with time zone NOT NULL,
        "Status" character varying(20) NOT NULL,
        "Tentativas" integer NOT NULL DEFAULT 0,
        "ProximaTentativaEm" timestamp with time zone NOT NULL,
        "BloqueadoAte" timestamp with time zone,
        "BloqueadoPor" character varying(100),
        "ProcessadoEm" timestamp with time zone,
        "UltimoErro" character varying(1000),
        CONSTRAINT "PK_OutboxMensagem" PRIMARY KEY ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM comum."__EFMigrationsHistory" WHERE "MigrationId" = '20261126222626_InicialComum') THEN
    CREATE INDEX "IX_Auditoria_EmpresaId_OcorreuEm" ON comum."Auditoria" ("EmpresaId", "OcorreuEm");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM comum."__EFMigrationsHistory" WHERE "MigrationId" = '20261126222626_InicialComum') THEN
    CREATE INDEX "IX_Auditoria_Entidade_EntidadeId_OcorreuEm" ON comum."Auditoria" ("Entidade", "EntidadeId", "OcorreuEm");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM comum."__EFMigrationsHistory" WHERE "MigrationId" = '20261126222626_InicialComum') THEN
    CREATE INDEX "IX_Auditoria_OcorreuEm" ON comum."Auditoria" ("OcorreuEm");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM comum."__EFMigrationsHistory" WHERE "MigrationId" = '20261126222626_InicialComum') THEN
    CREATE INDEX "IX_OutboxMensagem_Fila" ON comum."OutboxMensagem" ("ProximaTentativaEm") WHERE "Status" = 'Pendente';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM comum."__EFMigrationsHistory" WHERE "MigrationId" = '20261126222626_InicialComum') THEN
    CREATE INDEX "IX_OutboxMensagem_Status_ProcessadoEm" ON comum."OutboxMensagem" ("Status", "ProcessadoEm");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM comum."__EFMigrationsHistory" WHERE "MigrationId" = '20261126222626_InicialComum') THEN
    INSERT INTO comum."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261126222626_InicialComum', '10.0.15');
    END IF;
END $EF$;
COMMIT;


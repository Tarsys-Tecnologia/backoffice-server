START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM gestao."__EFMigrationsHistory" WHERE "MigrationId" = '20261201132343_AdicionarEmpresas') THEN
    CREATE TABLE gestao."Empresa" (
        "Id" uuid NOT NULL,
        "Codigo" character varying(20) NOT NULL,
        "Nome" character varying(150) NOT NULL,
        "NomeFantasia" character varying(150),
        "Documento" character varying(14),
        "ContatoNome" character varying(150),
        "ContatoEmail" character varying(254),
        "ContatoTelefone" character varying(20),
        "FusoHorario" character varying(64) NOT NULL,
        "Segmento" character varying(100),
        "Status" character varying(20) NOT NULL,
        "CriadaEm" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_Empresa" PRIMARY KEY ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM gestao."__EFMigrationsHistory" WHERE "MigrationId" = '20261201132343_AdicionarEmpresas') THEN
    CREATE TABLE gestao."ProdutoTarsys" (
        "Codigo" character varying(20) NOT NULL,
        "Nome" character varying(100) NOT NULL,
        "Licenciavel" boolean NOT NULL,
        CONSTRAINT "PK_ProdutoTarsys" PRIMARY KEY ("Codigo")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM gestao."__EFMigrationsHistory" WHERE "MigrationId" = '20261201132343_AdicionarEmpresas') THEN
    CREATE TABLE gestao."Unidade" (
        "Id" uuid NOT NULL,
        "EmpresaId" uuid NOT NULL,
        "Nome" character varying(100) NOT NULL,
        "NomeNormalizado" character varying(100) NOT NULL,
        "Ativa" boolean NOT NULL,
        "CriadaEm" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_Unidade" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_Unidade_Empresa_EmpresaId" FOREIGN KEY ("EmpresaId") REFERENCES gestao."Empresa" ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM gestao."__EFMigrationsHistory" WHERE "MigrationId" = '20261201132343_AdicionarEmpresas') THEN
    INSERT INTO gestao."Empresa" ("Id", "Codigo", "ContatoEmail", "ContatoNome", "ContatoTelefone", "CriadaEm", "Documento", "FusoHorario", "Nome", "NomeFantasia", "Segmento", "Status")
    VALUES ('0193a100-0000-7000-8000-000000000001', 'TARSYS', NULL, NULL, NULL, TIMESTAMPTZ '2026-12-01T00:00:00+00:00', NULL, 'America/Araguaina', 'Tarsys Tecnologia', NULL, NULL, 'Ativa');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM gestao."__EFMigrationsHistory" WHERE "MigrationId" = '20261201132343_AdicionarEmpresas') THEN
    INSERT INTO gestao."ProdutoTarsys" ("Codigo", "Licenciavel", "Nome")
    VALUES ('BACKOFFICE', FALSE, 'Backoffice');
    INSERT INTO gestao."ProdutoTarsys" ("Codigo", "Licenciavel", "Nome")
    VALUES ('CRM', TRUE, 'Tarsys CRM');
    INSERT INTO gestao."ProdutoTarsys" ("Codigo", "Licenciavel", "Nome")
    VALUES ('TARSYSBOT', TRUE, 'TarsysBot');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM gestao."__EFMigrationsHistory" WHERE "MigrationId" = '20261201132343_AdicionarEmpresas') THEN
    INSERT INTO gestao."Unidade" ("Id", "Ativa", "CriadaEm", "EmpresaId", "Nome", "NomeNormalizado")
    VALUES ('0193a100-0000-7000-8000-000000000002', TRUE, TIMESTAMPTZ '2026-12-01T00:00:00+00:00', '0193a100-0000-7000-8000-000000000001', 'Matriz', 'matriz');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM gestao."__EFMigrationsHistory" WHERE "MigrationId" = '20261201132343_AdicionarEmpresas') THEN
    CREATE UNIQUE INDEX "IX_Empresa_Codigo" ON gestao."Empresa" ("Codigo");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM gestao."__EFMigrationsHistory" WHERE "MigrationId" = '20261201132343_AdicionarEmpresas') THEN
    CREATE UNIQUE INDEX "IX_Unidade_EmpresaId_NomeNormalizado" ON gestao."Unidade" ("EmpresaId", "NomeNormalizado");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM gestao."__EFMigrationsHistory" WHERE "MigrationId" = '20261201132343_AdicionarEmpresas') THEN
    INSERT INTO gestao."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261201132343_AdicionarEmpresas', '10.0.15');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM gestao."__EFMigrationsHistory" WHERE "MigrationId" = '20261201152732_AdicionarLicencas') THEN
    CREATE TABLE gestao."Licenca" (
        "Id" uuid NOT NULL,
        "EmpresaId" uuid NOT NULL,
        "Produto" character varying(20) NOT NULL,
        "Plano" character varying(100) NOT NULL,
        "Status" character varying(20) NOT NULL,
        "ValidaDe" timestamp with time zone NOT NULL,
        "ValidaAte" timestamp with time zone,
        "CriadaEm" timestamp with time zone NOT NULL,
        "AlteradaEm" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_Licenca" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_Licenca_Empresa_EmpresaId" FOREIGN KEY ("EmpresaId") REFERENCES gestao."Empresa" ("Id") ON DELETE RESTRICT,
        CONSTRAINT "FK_Licenca_ProdutoTarsys_Produto" FOREIGN KEY ("Produto") REFERENCES gestao."ProdutoTarsys" ("Codigo") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM gestao."__EFMigrationsHistory" WHERE "MigrationId" = '20261201152732_AdicionarLicencas') THEN
    CREATE INDEX "IX_Licenca_Produto" ON gestao."Licenca" ("Produto");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM gestao."__EFMigrationsHistory" WHERE "MigrationId" = '20261201152732_AdicionarLicencas') THEN
    CREATE UNIQUE INDEX "IX_Licenca_Vigente" ON gestao."Licenca" ("EmpresaId", "Produto") WHERE "Status" <> 'Cancelada';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM gestao."__EFMigrationsHistory" WHERE "MigrationId" = '20261201152732_AdicionarLicencas') THEN
    INSERT INTO gestao."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261201152732_AdicionarLicencas', '10.0.15');
    END IF;
END $EF$;
COMMIT;


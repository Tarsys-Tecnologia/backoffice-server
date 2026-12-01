DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM pg_namespace WHERE nspname = 'gestao') THEN
        CREATE SCHEMA gestao;
    END IF;
END $EF$;
CREATE TABLE IF NOT EXISTS gestao."__EFMigrationsHistory" (
    "MigrationId" character varying(150) NOT NULL,
    "ProductVersion" character varying(32) NOT NULL,
    CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY ("MigrationId")
);

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM gestao."__EFMigrationsHistory" WHERE "MigrationId" = '20261126222631_InicialGestao') THEN
    INSERT INTO gestao."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261126222631_InicialGestao', '10.0.15');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM gestao."__EFMigrationsHistory" WHERE "MigrationId" = '20261201002559_AdicionarParametros') THEN
        IF NOT EXISTS(SELECT 1 FROM pg_namespace WHERE nspname = 'gestao') THEN
            CREATE SCHEMA gestao;
        END IF;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM gestao."__EFMigrationsHistory" WHERE "MigrationId" = '20261201002559_AdicionarParametros') THEN
    CREATE TABLE gestao."ParametroDefinicao" (
        "Id" uuid NOT NULL,
        "Chave" character varying(150) NOT NULL,
        "Tipo" character varying(20) NOT NULL,
        "ValorPadrao" jsonb NOT NULL,
        "Modulo" character varying(50) NOT NULL,
        "EscoposPermitidos" varchar(20)[] NOT NULL,
        "Descricao" character varying(500) NOT NULL,
        "Minimo" numeric,
        "Maximo" numeric,
        "ValoresPermitidos" jsonb,
        "SomenteStaff" boolean NOT NULL,
        CONSTRAINT "PK_ParametroDefinicao" PRIMARY KEY ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM gestao."__EFMigrationsHistory" WHERE "MigrationId" = '20261201002559_AdicionarParametros') THEN
    CREATE TABLE gestao."ParametroValor" (
        "Id" uuid NOT NULL,
        "DefinicaoId" uuid NOT NULL,
        "Escopo" character varying(20) NOT NULL,
        "EscopoId" uuid NOT NULL,
        "Valor" jsonb NOT NULL,
        "AlteradoEm" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_ParametroValor" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_ParametroValor_ParametroDefinicao_DefinicaoId" FOREIGN KEY ("DefinicaoId") REFERENCES gestao."ParametroDefinicao" ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM gestao."__EFMigrationsHistory" WHERE "MigrationId" = '20261201002559_AdicionarParametros') THEN
    INSERT INTO gestao."ParametroDefinicao" ("Id", "Chave", "Descricao", "EscoposPermitidos", "Maximo", "Minimo", "Modulo", "SomenteStaff", "Tipo", "ValorPadrao", "ValoresPermitidos")
    VALUES ('0193a000-0000-7000-8000-000000000001', 'auth.tokenAcesso.minutos', 'Validade do access token, em minutos.', ARRAY['Sistema','Empresa']::varchar(20)[], 15.0, 5.0, 'BACKOFFICE.AUTH', TRUE, 'int', '10', NULL);
    INSERT INTO gestao."ParametroDefinicao" ("Id", "Chave", "Descricao", "EscoposPermitidos", "Maximo", "Minimo", "Modulo", "SomenteStaff", "Tipo", "ValorPadrao", "ValoresPermitidos")
    VALUES ('0193a000-0000-7000-8000-000000000002', 'auth.sessao.colaborador.maximoHoras', 'Duração máxima da sessão do Colaborador (o turno), em horas.', ARRAY['Sistema','Empresa']::varchar(20)[], 16.0, 1.0, 'BACKOFFICE.AUTH', TRUE, 'int', '12', NULL);
    INSERT INTO gestao."ParametroDefinicao" ("Id", "Chave", "Descricao", "EscoposPermitidos", "Maximo", "Minimo", "Modulo", "SomenteStaff", "Tipo", "ValorPadrao", "ValoresPermitidos")
    VALUES ('0193a000-0000-7000-8000-000000000003', 'auth.sessao.colaborador.ociosoMinutos', 'Tempo sem renovar o token até a sessão do Colaborador cair, em minutos.', ARRAY['Sistema','Empresa']::varchar(20)[], 240.0, 5.0, 'BACKOFFICE.AUTH', TRUE, 'int', '120', NULL);
    INSERT INTO gestao."ParametroDefinicao" ("Id", "Chave", "Descricao", "EscoposPermitidos", "Maximo", "Minimo", "Modulo", "SomenteStaff", "Tipo", "ValorPadrao", "ValoresPermitidos")
    VALUES ('0193a000-0000-7000-8000-000000000004', 'auth.sessao.privilegiada.maximoHoras', 'Duração máxima da sessão de Administrador, Gerente e Staff, em horas.', ARRAY['Sistema','Empresa']::varchar(20)[], 12.0, 1.0, 'BACKOFFICE.AUTH', TRUE, 'int', '12', NULL);
    INSERT INTO gestao."ParametroDefinicao" ("Id", "Chave", "Descricao", "EscoposPermitidos", "Maximo", "Minimo", "Modulo", "SomenteStaff", "Tipo", "ValorPadrao", "ValoresPermitidos")
    VALUES ('0193a000-0000-7000-8000-000000000005', 'auth.sessao.privilegiada.ociosoMinutos', 'Tempo sem renovar o token até a sessão privilegiada cair, em minutos.', ARRAY['Sistema','Empresa']::varchar(20)[], 60.0, 5.0, 'BACKOFFICE.AUTH', TRUE, 'int', '30', NULL);
    INSERT INTO gestao."ParametroDefinicao" ("Id", "Chave", "Descricao", "EscoposPermitidos", "Maximo", "Minimo", "Modulo", "SomenteStaff", "Tipo", "ValorPadrao", "ValoresPermitidos")
    VALUES ('0193a000-0000-7000-8000-000000000006', 'auth.codigoEmail.validadeMinutos', 'Validade do código de 2FA enviado por e-mail, em minutos.', ARRAY['Sistema','Empresa']::varchar(20)[], 15.0, 5.0, 'BACKOFFICE.AUTH', TRUE, 'int', '10', NULL);
    INSERT INTO gestao."ParametroDefinicao" ("Id", "Chave", "Descricao", "EscoposPermitidos", "Maximo", "Minimo", "Modulo", "SomenteStaff", "Tipo", "ValorPadrao", "ValoresPermitidos")
    VALUES ('0193a000-0000-7000-8000-000000000007', 'auth.bloqueio.tentativas', 'Erros seguidos de senha até o bloqueio temporário.', ARRAY['Sistema','Empresa']::varchar(20)[], 10.0, 3.0, 'BACKOFFICE.AUTH', TRUE, 'int', '5', NULL);
    INSERT INTO gestao."ParametroDefinicao" ("Id", "Chave", "Descricao", "EscoposPermitidos", "Maximo", "Minimo", "Modulo", "SomenteStaff", "Tipo", "ValorPadrao", "ValoresPermitidos")
    VALUES ('0193a000-0000-7000-8000-000000000008', 'auth.bloqueio.minutos', 'Duração do bloqueio temporário, em minutos.', ARRAY['Sistema','Empresa']::varchar(20)[], 60.0, 5.0, 'BACKOFFICE.AUTH', TRUE, 'int', '15', NULL);
    INSERT INTO gestao."ParametroDefinicao" ("Id", "Chave", "Descricao", "EscoposPermitidos", "Maximo", "Minimo", "Modulo", "SomenteStaff", "Tipo", "ValorPadrao", "ValoresPermitidos")
    VALUES ('0193a000-0000-7000-8000-000000000009', 'auth.senhaProvisoria.validadeHoras', 'Validade da senha provisória, em horas.', ARRAY['Sistema','Empresa']::varchar(20)[], 168.0, 1.0, 'BACKOFFICE.AUTH', TRUE, 'int', '72', NULL);
    INSERT INTO gestao."ParametroDefinicao" ("Id", "Chave", "Descricao", "EscoposPermitidos", "Maximo", "Minimo", "Modulo", "SomenteStaff", "Tipo", "ValorPadrao", "ValoresPermitidos")
    VALUES ('0193a000-0000-7000-8000-000000000010', 'auth.convite.validadeHoras', 'Validade do link de convite, em horas.', ARRAY['Sistema','Empresa']::varchar(20)[], 168.0, 1.0, 'BACKOFFICE.AUTH', TRUE, 'int', '72', NULL);
    INSERT INTO gestao."ParametroDefinicao" ("Id", "Chave", "Descricao", "EscoposPermitidos", "Maximo", "Minimo", "Modulo", "SomenteStaff", "Tipo", "ValorPadrao", "ValoresPermitidos")
    VALUES ('0193a000-0000-7000-8000-000000000011', 'auth.senha.tamanhoMinimo', 'Tamanho mínimo da senha.', ARRAY['Sistema','Empresa']::varchar(20)[], 64.0, 8.0, 'BACKOFFICE.AUTH', TRUE, 'int', '8', NULL);
    INSERT INTO gestao."ParametroDefinicao" ("Id", "Chave", "Descricao", "EscoposPermitidos", "Maximo", "Minimo", "Modulo", "SomenteStaff", "Tipo", "ValorPadrao", "ValoresPermitidos")
    VALUES ('0193a000-0000-7000-8000-000000000012', 'auth.suporte.duracaoMinutos', 'Duração da sessão de suporte do staff, em minutos.', ARRAY['Sistema','Empresa']::varchar(20)[], 240.0, 15.0, 'BACKOFFICE.AUTH', TRUE, 'int', '60', NULL);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM gestao."__EFMigrationsHistory" WHERE "MigrationId" = '20261201002559_AdicionarParametros') THEN
    CREATE UNIQUE INDEX "IX_ParametroDefinicao_Chave" ON gestao."ParametroDefinicao" ("Chave");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM gestao."__EFMigrationsHistory" WHERE "MigrationId" = '20261201002559_AdicionarParametros') THEN
    CREATE UNIQUE INDEX "IX_ParametroValor_DefinicaoId_Escopo_EscopoId" ON gestao."ParametroValor" ("DefinicaoId", "Escopo", "EscopoId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM gestao."__EFMigrationsHistory" WHERE "MigrationId" = '20261201002559_AdicionarParametros') THEN
    INSERT INTO gestao."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261201002559_AdicionarParametros', '10.0.15');
    END IF;
END $EF$;
COMMIT;


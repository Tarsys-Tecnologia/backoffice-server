START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM gestao."__EFMigrationsHistory" WHERE "MigrationId" = '20261203163317_AdicionarModulosProduto') THEN
    CREATE TABLE gestao."Modulo" (
        "Codigo" character varying(40) NOT NULL,
        "Produto" character varying(20) NOT NULL,
        "Nome" character varying(100) NOT NULL,
        "Ordem" integer NOT NULL,
        CONSTRAINT "PK_Modulo" PRIMARY KEY ("Codigo"),
        CONSTRAINT "CK_Modulo_Codigo" CHECK ("Codigo" ~ '^(CRM|BOT)[.][A-Z_]+$'),
        CONSTRAINT "FK_Modulo_ProdutoTarsys_Produto" FOREIGN KEY ("Produto") REFERENCES gestao."ProdutoTarsys" ("Codigo") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM gestao."__EFMigrationsHistory" WHERE "MigrationId" = '20261203163317_AdicionarModulosProduto') THEN
    INSERT INTO gestao."Modulo" ("Codigo", "Nome", "Ordem", "Produto")
    VALUES ('BOT.ATENDIMENTO', 'Atendimento', 2, 'TARSYSBOT');
    INSERT INTO gestao."Modulo" ("Codigo", "Nome", "Ordem", "Produto")
    VALUES ('BOT.AUTOMACOES', 'Automações', 3, 'TARSYSBOT');
    INSERT INTO gestao."Modulo" ("Codigo", "Nome", "Ordem", "Produto")
    VALUES ('BOT.CAMPANHAS', 'Campanhas', 4, 'TARSYSBOT');
    INSERT INTO gestao."Modulo" ("Codigo", "Nome", "Ordem", "Produto")
    VALUES ('BOT.CORE', 'Núcleo', 1, 'TARSYSBOT');
    INSERT INTO gestao."Modulo" ("Codigo", "Nome", "Ordem", "Produto")
    VALUES ('BOT.FLUXOS', 'Fluxos', 5, 'TARSYSBOT');
    INSERT INTO gestao."Modulo" ("Codigo", "Nome", "Ordem", "Produto")
    VALUES ('CRM.CORE', 'Núcleo', 1, 'CRM');
    INSERT INTO gestao."Modulo" ("Codigo", "Nome", "Ordem", "Produto")
    VALUES ('CRM.FUNIL', 'Funil', 4, 'CRM');
    INSERT INTO gestao."Modulo" ("Codigo", "Nome", "Ordem", "Produto")
    VALUES ('CRM.IMPORTACAO', 'Importação', 3, 'CRM');
    INSERT INTO gestao."Modulo" ("Codigo", "Nome", "Ordem", "Produto")
    VALUES ('CRM.INTERACOES', 'Interações', 5, 'CRM');
    INSERT INTO gestao."Modulo" ("Codigo", "Nome", "Ordem", "Produto")
    VALUES ('CRM.VENDA_RAPIDA', 'Venda rápida', 2, 'CRM');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM gestao."__EFMigrationsHistory" WHERE "MigrationId" = '20261203163317_AdicionarModulosProduto') THEN
    CREATE UNIQUE INDEX "IX_Modulo_Produto_Ordem" ON gestao."Modulo" ("Produto", "Ordem");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM gestao."__EFMigrationsHistory" WHERE "MigrationId" = '20261203163317_AdicionarModulosProduto') THEN
    INSERT INTO gestao."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261203163317_AdicionarModulosProduto', '10.0.15');
    END IF;
END $EF$;
COMMIT;


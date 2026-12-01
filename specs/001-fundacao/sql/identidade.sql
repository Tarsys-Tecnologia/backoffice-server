DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM pg_namespace WHERE nspname = 'identidade') THEN
        CREATE SCHEMA identidade;
    END IF;
END $EF$;
CREATE TABLE IF NOT EXISTS identidade."__EFMigrationsHistory" (
    "MigrationId" character varying(150) NOT NULL,
    "ProductVersion" character varying(32) NOT NULL,
    CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY ("MigrationId")
);

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM identidade."__EFMigrationsHistory" WHERE "MigrationId" = '20261126222636_InicialIdentidade') THEN
    INSERT INTO identidade."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261126222636_InicialIdentidade', '10.0.15');
    END IF;
END $EF$;
COMMIT;


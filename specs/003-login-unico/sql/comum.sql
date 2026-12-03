START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM comum."__EFMigrationsHistory" WHERE "MigrationId" = '20261202105027_AdicionarChavesDataProtection') THEN
    CREATE TABLE comum."ChaveDataProtection" (
        "Id" integer GENERATED ALWAYS AS IDENTITY,
        "NomeAmigavel" character varying(100),
        "Xml" text NOT NULL,
        CONSTRAINT "PK_ChaveDataProtection" PRIMARY KEY ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM comum."__EFMigrationsHistory" WHERE "MigrationId" = '20261202105027_AdicionarChavesDataProtection') THEN
    INSERT INTO comum."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261202105027_AdicionarChavesDataProtection', '10.0.15');
    END IF;
END $EF$;
COMMIT;


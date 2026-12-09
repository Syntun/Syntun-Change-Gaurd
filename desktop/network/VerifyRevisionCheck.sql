-- Optional administrator test. Run on a test copy of SyntunChangeGuard.
-- Simulates two clients that both read the same revision. All mutations roll back.
USE [SyntunChangeGuard];
GO
SET NOCOUNT ON;
DECLARE @ReadByA uniqueidentifier, @ReadByB uniqueidentifier;
BEGIN TRY
    BEGIN TRANSACTION;
    SELECT @ReadByA = Stamp, @ReadByB = Stamp FROM dbo.ChangeGuardCatalog WITH (UPDLOCK, HOLDLOCK) WHERE Id = 1;
    IF @ReadByA IS NULL THROW 51003, 'Catalog row missing', 1;
    EXEC dbo.ChangeGuardSave @ReadByA, N'{"version":1,"topics":[],"threshold":0.92}';
    IF NOT EXISTS (SELECT 1 FROM dbo.ChangeGuardCatalog WHERE Id = 1 AND Stamp <> @ReadByA AND JSON_VALUE(Payload,'$.version')='1')
        THROW 51003, 'First write failed', 1;
    EXEC dbo.ChangeGuardSave @ReadByB, N'{"version":1,"topics":[],"threshold":0.95}';
    THROW 51003, 'Stale client was unexpectedly allowed to overwrite', 1;
END TRY
BEGIN CATCH
    DECLARE @Error int = ERROR_NUMBER();
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    IF @Error <> 51001 THROW;
    PRINT 'PASS: fresh write accepted; stale client rejected. Test changes rolled back.';
END CATCH;
GO

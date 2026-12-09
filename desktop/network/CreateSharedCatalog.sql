-- Run once in SSMS as the SQL Server administrator. Safe to rerun.
USE [master];
GO
IF DB_ID(N'SyntunChangeGuard') IS NULL CREATE DATABASE [SyntunChangeGuard];
GO
USE [SyntunChangeGuard];
GO
IF OBJECT_ID(N'dbo.ChangeGuardCatalog', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ChangeGuardCatalog
    (
        Id tinyint NOT NULL PRIMARY KEY CHECK (Id = 1),
        Stamp uniqueidentifier NOT NULL,
        Payload nvarchar(max) NULL CHECK (Payload IS NULL OR ISJSON(Payload) = 1)
    );
END;
IF NOT EXISTS (SELECT 1 FROM dbo.ChangeGuardCatalog WHERE Id = 1)
    INSERT dbo.ChangeGuardCatalog(Id, Stamp, Payload) VALUES(1, NEWID(), NULL);
GO
CREATE OR ALTER PROCEDURE dbo.ChangeGuardRead
AS
BEGIN
    SET NOCOUNT ON;
    SELECT Stamp, Payload FROM dbo.ChangeGuardCatalog WHERE Id = 1;
END;
GO
CREATE OR ALTER PROCEDURE dbo.ChangeGuardSave
    @Expected uniqueidentifier,
    @Payload nvarchar(max)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @Payload IS NULL OR ISJSON(@Payload) <> 1 THROW 51002, 'Invalid catalog JSON.', 1;
    DECLARE @Next uniqueidentifier = NEWID();
    UPDATE dbo.ChangeGuardCatalog
       SET Stamp = @Next, Payload = @Payload
     WHERE Id = 1 AND Stamp = @Expected;
    IF @@ROWCOUNT <> 1 THROW 51001, 'Catalog was updated. Reload before saving.', 1;
    SELECT @Next;
END;
GO
IF DATABASE_PRINCIPAL_ID(N'ChangeGuardEditors') IS NULL CREATE ROLE ChangeGuardEditors;
GRANT EXECUTE ON OBJECT::dbo.ChangeGuardRead TO ChangeGuardEditors;
GRANT EXECUTE ON OBJECT::dbo.ChangeGuardSave TO ChangeGuardEditors;
GO
-- Add each existing server login as a database user and grant the role.
-- Replace DOMAIN\SyntunTeam with your real Windows group or your SQL login.
-- CREATE USER [DOMAIN\SyntunTeam] FOR LOGIN [DOMAIN\SyntunTeam];
-- ALTER ROLE ChangeGuardEditors ADD MEMBER [DOMAIN\SyntunTeam];

-- Define application access. Map the runtime account separately after installation.

-- Require autocommit so the script can safely manage its own transaction.
IF @@TRANCOUNT <> 0 OR (@@OPTIONS & 2) = 2
BEGIN
    RAISERROR('Use a new SSMS window with autocommit enabled.', 16, 1);
    RETURN;
END;

SET NOCOUNT ON;
SET XACT_ABORT ON;

-- Prevent changes to system or read-only databases.
IF DB_ID() <= 4 OR DATABASEPROPERTYEX(DB_NAME(), 'Updateability') <> 'READ_WRITE'
BEGIN
    THROW 51000, 'Select the writable application database in SSMS.', 1;
END;

IF OBJECT_ID(N'dbo.PurgeExpiredAudit', N'P') IS NULL OR OBJECT_ID(N'dbo.Credential', N'U') IS NULL
BEGIN
    THROW 51002, 'Run 001_CreateSchema.sql first.', 1;
END;

BEGIN TRY
    BEGIN TRANSACTION;

    -- VaultRuntime grants the app data access but no schema privileges.
    CREATE ROLE VaultRuntime AUTHORIZATION dbo;

    -- The app marks accounts as deleted, so it needs no permission to delete user rows.
    GRANT SELECT, INSERT, UPDATE ON dbo.AspNetUsers TO VaultRuntime;
    GRANT SELECT ON dbo.AspNetRoles TO VaultRuntime;
    GRANT SELECT, INSERT, DELETE ON dbo.AspNetUserRoles TO VaultRuntime;
    GRANT SELECT ON dbo.AspNetUserClaims TO VaultRuntime;
    GRANT SELECT ON dbo.AspNetRoleClaims TO VaultRuntime;
    GRANT SELECT ON dbo.AspNetUserLogins TO VaultRuntime;
    GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.AspNetUserTokens TO VaultRuntime;
    GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.Vault TO VaultRuntime;
    GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.VaultMember TO VaultRuntime;
    GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.Credential TO VaultRuntime;

    -- The app can delete old audit events only through the retention procedure.
    GRANT SELECT, INSERT ON dbo.AuditEvent TO VaultRuntime;
    GRANT EXECUTE ON dbo.PurgeExpiredAudit TO VaultRuntime;

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0
    BEGIN
        ROLLBACK TRANSACTION;
    END;

    THROW;
END CATCH;

-- Undo 002. Credential rows retain their original Environment text.

-- Stop the application and verify your backup first.
DECLARE @ConfirmDatabase NVARCHAR(256) = NULL;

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

IF @ConfirmDatabase IS NULL OR @ConfirmDatabase <> DB_NAME()
BEGIN
    THROW 51200, 'Confirm the exact target database in a private copy before rollback.', 1;
END;

-- Confirm the environment table, foreign key and index are all in place.
IF OBJECT_ID(N'dbo.CredentialEnvironment', N'U') IS NULL
    OR OBJECT_ID(N'dbo.FK_Credential_CredentialEnvironment_Environment', N'F') IS NULL
    OR NOT EXISTS (
        SELECT 1 FROM sys.indexes
        WHERE [object_id] = OBJECT_ID(N'dbo.Credential') AND [name] = N'IX_Credential_Environment'
    )
BEGIN
    THROW 51201, 'Expected the complete 002 installation. Review the selected database.', 1;
END;

BEGIN TRY
    BEGIN TRANSACTION;

    -- Stop if rollback would discard custom environments or colors.
    IF (SELECT COUNT(*) FROM dbo.CredentialEnvironment) <> 2
        OR NOT EXISTS (
            SELECT 1 FROM dbo.CredentialEnvironment
            WHERE [Name] COLLATE Latin1_General_100_BIN2 = N'Prod' AND [BadgeColor] = 'danger'
        )
        OR NOT EXISTS (
            SELECT 1 FROM dbo.CredentialEnvironment
            WHERE [Name] COLLATE Latin1_General_100_BIN2 = N'Dev' AND [BadgeColor] = 'secondary'
        )
    BEGIN
        THROW 51202, 'Environment choices have changed. Preserve them and use a corrective script.', 1;
    END;

    -- Preserve extra columns, triggers and custom permissions.
    IF (SELECT COUNT(*) FROM sys.columns WHERE [object_id] = OBJECT_ID(N'dbo.CredentialEnvironment')) <> 2
        OR EXISTS (SELECT 1 FROM sys.triggers WHERE [parent_id] = OBJECT_ID(N'dbo.CredentialEnvironment'))
        OR EXISTS (
            SELECT 1 FROM sys.database_permissions
            WHERE [class] = 1 AND [major_id] = OBJECT_ID(N'dbo.CredentialEnvironment')
                AND ([grantee_principal_id] <> DATABASE_PRINCIPAL_ID(N'VaultRuntime')
                    OR [permission_name] <> 'SELECT' OR [state] <> 'G' OR [minor_id] <> 0)
        )
    BEGIN
        THROW 51203, 'Review the customized lookup or permissions before rollback.', 1;
    END;

    ALTER TABLE dbo.Credential DROP CONSTRAINT FK_Credential_CredentialEnvironment_Environment;
    DROP INDEX IX_Credential_Environment ON dbo.Credential;
    DROP TABLE dbo.CredentialEnvironment;

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0
    BEGIN
        ROLLBACK TRANSACTION;
    END;

    THROW;
END CATCH;

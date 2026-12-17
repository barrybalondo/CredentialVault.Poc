-- Undo a new installation only, before first startup. Never use against a live vault.

-- Stop the application and verify your backup first.
DECLARE @ConfirmDatabase NVARCHAR(256) = NULL;
-- If you created the initial admins, enter both original email addresses below.
DECLARE @AdminEmail1 NVARCHAR(MAX) = NULL;
DECLARE @AdminEmail2 NVARCHAR(MAX) = NULL;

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

-- Undo 002 before removing the vault tables.
IF OBJECT_ID(N'dbo.CredentialEnvironment', N'U') IS NOT NULL
BEGIN
    THROW 51204, 'Undo 002 before removing the initial schema.', 1;
END;

IF OBJECT_ID(N'dbo.PurgeExpiredAudit', N'P') IS NULL OR OBJECT_ID(N'dbo.Vault', N'U') IS NULL
BEGIN
    THROW 51205, 'Expected the initial vault schema. Check the selected database.', 1;
END;

-- Remove all members from VaultRuntime before dropping the role.
IF EXISTS (
    SELECT 1 FROM sys.database_role_members
    WHERE [role_principal_id] = DATABASE_PRINCIPAL_ID(N'VaultRuntime')
)
BEGIN
    THROW 51206, 'Review and remove VaultRuntime membership before rollback.', 1;
END;

BEGIN TRY
    BEGIN TRANSACTION;

    -- Stop if any app data remains, including deleted credentials and audit events.
    IF EXISTS (SELECT 1 FROM dbo.Credential)
        OR EXISTS (SELECT 1 FROM dbo.VaultMember)
        OR EXISTS (SELECT 1 FROM dbo.AuditEvent)
        OR EXISTS (SELECT 1 FROM dbo.AspNetUserClaims)
        OR EXISTS (SELECT 1 FROM dbo.AspNetRoleClaims)
        OR EXISTS (SELECT 1 FROM dbo.AspNetUserLogins)
        OR EXISTS (SELECT 1 FROM dbo.AspNetUserTokens)
    BEGIN
        THROW 51207, 'Application data exists. Rollback refused.', 1;
    END;

    -- Only the two original pending admins and their private vaults may remain.
    IF EXISTS (SELECT 1 FROM dbo.AspNetUsers) OR EXISTS (SELECT 1 FROM dbo.AspNetRoles)
        OR EXISTS (SELECT 1 FROM dbo.Vault)
    BEGIN
        IF @AdminEmail1 IS NULL OR @AdminEmail2 IS NULL OR @AdminEmail1 = @AdminEmail2
            OR (SELECT COUNT(*) FROM dbo.AspNetUsers) <> 2
            OR (SELECT COUNT(*) FROM dbo.AspNetRoles) <> 1
            OR (SELECT COUNT(*) FROM dbo.AspNetUserRoles) <> 2
            OR (SELECT COUNT(*) FROM dbo.Vault) <> 2
            OR (
                SELECT COUNT(*)
                FROM dbo.AspNetUsers AS U
                INNER JOIN dbo.AspNetUserRoles AS UR ON UR.[UserId] = U.[Id]
                INNER JOIN dbo.AspNetRoles AS R ON R.[Id] = UR.[RoleId]
                INNER JOIN dbo.Vault AS V ON V.[OwnerUserId] = U.[Id]
                WHERE U.[Email] IN (@AdminEmail1, @AdminEmail2) AND U.[EmailConfirmed] = 0
                    AND U.[InvitedDate] IS NULL AND U.[PasswordHash] IS NULL AND U.[LastSignIn] IS NULL
                    AND U.[PendingEmail] IS NULL AND U.[DeletedDate] IS NULL AND U.[IsDisabled] = 0
                    AND U.[DisplayName] = LEFT(U.[Email], CHARINDEX(N'@', U.[Email]) - 1)
                    AND R.[Name] = N'Admin' AND V.[Name] = N'My vault'
                    AND V.[Description] IS NULL AND V.[DeletedDate] IS NULL AND V.[CreatedByUserId] = U.[Id]
            ) <> 2
        BEGIN
            THROW 51208, 'Expected only the two confirmed seed addresses before first use. Rollback refused.', 1;
        END;
    END;

    -- Keep existing logins and database users.
    DROP ROLE IF EXISTS VaultRuntime;
    DROP PROCEDURE dbo.PurgeExpiredAudit;
    DROP TABLE dbo.VaultMember;
    DROP TABLE dbo.Credential;
    DROP TABLE dbo.Vault;
    DROP TABLE dbo.AspNetUserTokens;
    DROP TABLE dbo.AspNetUserRoles;
    DROP TABLE dbo.AspNetUserLogins;
    DROP TABLE dbo.AspNetUserClaims;
    DROP TABLE dbo.AspNetRoleClaims;
    DROP TABLE dbo.AuditEvent;
    DROP TABLE dbo.AspNetUsers;
    DROP TABLE dbo.AspNetRoles;

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0
    BEGIN
        ROLLBACK TRANSACTION;
    END;

    THROW;
END CATCH;

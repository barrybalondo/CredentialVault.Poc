-- Run in the vault database for either login type. Existing mappings keep their names.

-- Set the login, for example N'CredentialVaultApp' or N'DOMAIN\svc_CredentialVault'.
DECLARE @LoginName NVARCHAR(256) = NULL;
DECLARE @UserName NVARCHAR(256) = NULL; -- Optional. Defaults to the existing mapping or login name.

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

IF OBJECT_ID(N'dbo.CredentialEnvironment', N'U') IS NULL OR DATABASE_PRINCIPAL_ID(N'VaultRuntime') IS NULL
BEGIN
    THROW 51305, 'Complete the vault installation before mapping the runtime identity.', 1;
END;

IF NULLIF(LTRIM(RTRIM(@LoginName)), N'') IS NULL OR DATALENGTH(@LoginName) > 256
    OR DATALENGTH(@UserName) > 256
BEGIN
    THROW 51306, 'Supply the server login and check the optional user name.', 1;
END;

-- A login and its database user can have different names but must share the same ID.
DECLARE @LoginSid VARBINARY(85);
SELECT @LoginSid = [sid] FROM sys.server_principals
WHERE [name] = @LoginName AND [type] IN ('S', 'U', 'G') AND [is_disabled] = 0;

IF @LoginSid IS NULL OR IS_SRVROLEMEMBER(N'sysadmin', @LoginName) = 1
BEGIN
    THROW 51307, 'Select an existing, enabled, non-sysadmin application login.', 1;
END;

-- Reuse the existing database user when available.
IF @UserName IS NULL
BEGIN
    SELECT @UserName = [name] FROM sys.database_principals WHERE [sid] = @LoginSid;
    SET @UserName = COALESCE(@UserName, @LoginName);
END;

BEGIN TRY
    BEGIN TRANSACTION;

    -- Handle special characters in login and user names safely.
    DECLARE @Sql NVARCHAR(MAX);

    IF DATABASE_PRINCIPAL_ID(@UserName) IS NULL
    BEGIN
        SET @Sql = N'CREATE USER ' + QUOTENAME(@UserName) + N' FOR LOGIN ' + QUOTENAME(@LoginName) + N';';
        EXEC sys.sp_executesql @Sql;
    END;

    -- Grant access only to the matching user. Exclude built-in accounts.
    IF NOT EXISTS (
        SELECT 1 FROM sys.database_principals
        WHERE [name] = @UserName AND [sid] = @LoginSid AND [type] IN ('S', 'U', 'G')
            AND [principal_id] > 4
    )
    BEGIN
        THROW 51308, 'Database user does not match the specified login. Review the existing mapping.', 1;
    END;

    -- Skip the grant if the user is already a direct member.
    IF NOT EXISTS (
        SELECT 1 FROM sys.database_role_members
        WHERE [role_principal_id] = DATABASE_PRINCIPAL_ID(N'VaultRuntime')
            AND [member_principal_id] = DATABASE_PRINCIPAL_ID(@UserName)
    )
    BEGIN
        SET @Sql = N'ALTER ROLE VaultRuntime ADD MEMBER ' + QUOTENAME(@UserName) + N';';
        EXEC sys.sp_executesql @Sql;
    END;

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0
    BEGIN
        ROLLBACK TRANSACTION;
    END;

    THROW;
END CATCH;

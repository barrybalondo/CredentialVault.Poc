-- Create a SQL login only if it does not already exist.

-- Example login: N'CredentialVaultApp'. Use a private SSMS window.
DECLARE @LoginName NVARCHAR(256) = NULL;
DECLARE @Password NVARCHAR(MAX) = NULL;

-- Require autocommit so the script can safely manage its own transaction.
IF @@TRANCOUNT <> 0 OR (@@OPTIONS & 2) = 2
BEGIN
    RAISERROR('Use a new SSMS window with autocommit enabled.', 16, 1);
    RETURN;
END;

SET NOCOUNT ON;
SET XACT_ABORT ON;

-- Run this script in master. Set up the user in the vault database separately.
IF DB_NAME() <> N'master'
BEGIN
    THROW 51000, 'Run login provisioning in master on the intended SQL Server instance.', 1;
END;

IF NULLIF(LTRIM(RTRIM(@LoginName)), N'') IS NULL OR DATALENGTH(@LoginName) > 256
BEGIN
    THROW 51301, 'Supply a login name of 1 to 128 characters.', 1;
END;

IF SUSER_ID(@LoginName) IS NOT NULL
BEGIN
    THROW 51302, 'Login already exists. Verify the identity and continue with database user mapping.', 1;
END;

IF SERVERPROPERTY('IsIntegratedSecurityOnly') = 1
BEGIN
    THROW 51303, 'SQL logins require Mixed Mode. Consult the DBA or use Windows authentication.', 1;
END;

IF NULLIF(@Password, N'') IS NULL OR DATALENGTH(@Password) > 256
BEGIN
    THROW 51304, 'Supply a password of up to 128 characters that meets the server policy.', 1;
END;

BEGIN TRY
    BEGIN TRANSACTION;

    -- Escape special characters in the login name and password.
    DECLARE @Sql NVARCHAR(MAX) = N'CREATE LOGIN ' + QUOTENAME(@LoginName)
        + N' WITH PASSWORD = N' + QUOTENAME(@Password, '''') + N', CHECK_POLICY = ON;';
    EXEC sys.sp_executesql @Sql;

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0
    BEGIN
        ROLLBACK TRANSACTION;
    END;

    THROW;
END CATCH;

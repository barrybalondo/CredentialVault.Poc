-- Add the environment choices. Existing credential values stay in place.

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

IF OBJECT_ID(N'dbo.Credential', N'U') IS NULL OR DATABASE_PRINCIPAL_ID(N'VaultRuntime') IS NULL
BEGIN
    THROW 51101, 'Complete 001_Initialization first.', 1;
END;

-- The Admin role is created by the final step of 001.
IF NOT EXISTS (SELECT 1 FROM dbo.AspNetRoles WHERE [NormalizedName] = N'ADMIN')
BEGIN
    THROW 51101, 'Complete the initial administrator step in 001_Initialization first.', 1;
END;

IF OBJECT_ID(N'dbo.CredentialEnvironment', N'U') IS NOT NULL
BEGIN
    THROW 51102, 'The environment lookup already exists. Check the selected database.', 1;
END;

BEGIN TRY
    BEGIN TRANSACTION;

    CREATE TABLE dbo.CredentialEnvironment (
        [Name] NVARCHAR(20) NOT NULL,
        [BadgeColor] VARCHAR(9) NOT NULL CONSTRAINT DF_CredentialEnvironment_BadgeColor DEFAULT 'secondary',
        CONSTRAINT PK_CredentialEnvironment PRIMARY KEY ([Name]),
        CONSTRAINT CK_CredentialEnvironment_Name CHECK (
            LEN([Name]) > 0 AND DATALENGTH([Name]) = DATALENGTH(LTRIM(RTRIM([Name])))
        ),
        CONSTRAINT CK_CredentialEnvironment_BadgeColor CHECK (
            DATALENGTH([BadgeColor]) = LEN([BadgeColor])
            AND [BadgeColor] COLLATE Latin1_General_100_BIN2 IN (
                'primary', 'secondary', 'success', 'danger', 'warning', 'info', 'light', 'dark'
            )
        )
    );

    -- Retain every referenced label, including credentials still in Recently deleted.
    -- Use the standard badge colors for known labels and grey for custom ones.
    INSERT INTO dbo.CredentialEnvironment ([Name], [BadgeColor])
    SELECT DISTINCT
        C.[Environment],
        CASE C.[Environment]
            WHEN N'Prod' THEN 'danger'
            WHEN N'Pre-production' THEN 'warning'
            WHEN N'UAT' THEN 'info'
            WHEN N'Test' THEN 'primary'
            ELSE 'secondary'
        END
    FROM dbo.Credential AS C;

    -- Keep the two initial choices available even if they have not been used yet.
    INSERT INTO dbo.CredentialEnvironment ([Name], [BadgeColor])
    SELECT D.[Name], D.[BadgeColor]
    FROM (VALUES (N'Prod', 'danger'), (N'Dev', 'secondary')) AS D ([Name], [BadgeColor])
    WHERE NOT EXISTS (
        SELECT 1
        FROM dbo.CredentialEnvironment AS CE
        WHERE CE.[Name] = D.[Name]
    );

    -- Check that existing credentials also use valid environment names.
    ALTER TABLE dbo.Credential WITH CHECK
    ADD CONSTRAINT FK_Credential_CredentialEnvironment_Environment
        FOREIGN KEY ([Environment]) REFERENCES dbo.CredentialEnvironment ([Name]) ON DELETE NO ACTION;

    CREATE INDEX IX_Credential_Environment ON dbo.Credential ([Environment]);

    -- The app reads environment choices. The DBA maintains them.
    GRANT SELECT ON dbo.CredentialEnvironment TO VaultRuntime;

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0
    BEGIN
        ROLLBACK TRANSACTION;
    END;

    THROW;
END CATCH;

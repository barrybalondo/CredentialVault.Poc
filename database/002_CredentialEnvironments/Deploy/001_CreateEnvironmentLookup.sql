-- Do not roll back an existing transaction on error.
IF @@TRANCOUNT <> 0 OR (@@OPTIONS & 2) = 2
BEGIN
    RAISERROR('Run this file alone in an autocommit session.', 16, 1);
    RETURN;
END;

SET NOCOUNT ON;
SET XACT_ABORT ON;

IF OBJECT_ID(N'dbo.VaultDeploymentHistory', N'U') IS NULL
BEGIN
    THROW 51110, 'Select the intended database and run 001_Prepare.sql first.', 1;
END;

SET ANSI_PADDING ON;
BEGIN TRANSACTION;

DECLARE @Deployment INT = 0, @Step INT = 0;

SELECT TOP (1) @Deployment = [DeploymentNumber], @Step = [StepNumber]
FROM dbo.VaultDeploymentHistory WITH (TABLOCKX, HOLDLOCK)
WHERE [RolledBackAt] IS NULL
ORDER BY [DeploymentNumber] DESC, [StepNumber] DESC;

IF @Deployment <> 1 OR @Step <> 6
BEGIN
    THROW 51101, 'Expected deployment 001 through step 006. Check active history and run only the next step.', 1;
END;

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

INSERT INTO dbo.VaultDeploymentHistory ([DeploymentNumber], [StepNumber], [ScriptName])
VALUES (2, 1, N'001_CreateEnvironmentLookup.sql');

COMMIT TRANSACTION;

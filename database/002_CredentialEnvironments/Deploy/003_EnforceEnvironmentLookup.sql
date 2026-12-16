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

BEGIN TRANSACTION;

DECLARE @Deployment INT = 0, @Step INT = 0;

SELECT TOP (1) @Deployment = [DeploymentNumber], @Step = [StepNumber]
FROM dbo.VaultDeploymentHistory WITH (TABLOCKX, HOLDLOCK)
WHERE [RolledBackAt] IS NULL
ORDER BY [DeploymentNumber] DESC, [StepNumber] DESC;

IF @Deployment <> 2 OR @Step <> 2
BEGIN
    THROW 51101, 'Expected deployment 002 through step 002. Check active history and run only the next step.', 1;
END;

ALTER TABLE dbo.Credential WITH CHECK
ADD CONSTRAINT FK_Credential_CredentialEnvironment_Environment
    FOREIGN KEY ([Environment]) REFERENCES dbo.CredentialEnvironment ([Name]) ON DELETE NO ACTION;

CREATE INDEX IX_Credential_Environment ON dbo.Credential ([Environment]);

GRANT SELECT ON dbo.CredentialEnvironment TO VaultRuntime;

INSERT INTO dbo.VaultDeploymentHistory ([DeploymentNumber], [StepNumber], [ScriptName])
VALUES (2, 3, N'003_EnforceEnvironmentLookup.sql');

COMMIT TRANSACTION;

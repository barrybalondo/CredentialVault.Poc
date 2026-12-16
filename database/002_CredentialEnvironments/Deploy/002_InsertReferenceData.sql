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

IF @Deployment <> 2 OR @Step <> 1
BEGIN
    THROW 51101, 'Expected deployment 002 through step 001. Check active history and run only the next step.', 1;
END;

IF EXISTS (SELECT 1 FROM dbo.CredentialEnvironment WITH (TABLOCKX, HOLDLOCK))
BEGIN
    THROW 51103, 'Lookup has untracked data. Inspect it before seeding.', 1;
END;

-- Retain every referenced label, including credentials still in Recently deleted.
-- Preserve previous colors for the built-in labels and use grey for custom ones.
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

DECLARE @DataHash BINARY(32) = HASHBYTES('SHA2_256',
    (
        SELECT
            [Name], [BadgeColor]
        FROM dbo.CredentialEnvironment WITH (TABLOCKX, HOLDLOCK)
        ORDER BY [Name]
        FOR JSON PATH
    ));

INSERT INTO dbo.VaultDeploymentHistory ([DeploymentNumber], [StepNumber], [ScriptName], [DataHash])
VALUES (2, 2, N'002_InsertReferenceData.sql', @DataHash);

COMMIT TRANSACTION;

-- Operators may add environments after installation, for example
-- INSERT INTO dbo.CredentialEnvironment ([Name], [BadgeColor]) VALUES (N'QA', 'info');
-- INSERT INTO dbo.CredentialEnvironment ([Name]) VALUES (N'Sandbox');
-- Bootstrap text-bg-* suffixes are primary (blue), secondary (grey, default),
-- success (green), danger (red), warning (yellow), info (cyan), light (light grey),
-- and dark (dark grey). Use the lowercase suffix only.
